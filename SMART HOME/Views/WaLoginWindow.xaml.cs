using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SMART_HOME.Services;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SMART_HOME.Views
{
    public partial class WaLoginWindow : Window
    {
        private readonly DispatcherTimer _pollTimer = new();
        private readonly DispatcherTimer _countdownTimer = new();
        private int _countdownSeconds = 300;
        private string _sessionId = string.Empty;
        private bool _useRemoteServer = false;
        private bool _isPasswordVisible = false;
        private WebApplication? _tempAuthServer;

        private static readonly string UserProfileFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SMART_HOME", "desktop_user.txt");

        public string AuthenticatedPhone { get; private set; } = string.Empty;
        public string AuthenticatedName { get; private set; } = string.Empty;

        public WaLoginWindow()
        {
            InitializeComponent();

            _pollTimer.Interval = TimeSpan.FromSeconds(2);
            _pollTimer.Tick += PollTimer_Tick;

            _countdownTimer.Interval = TimeSpan.FromSeconds(1);
            _countdownTimer.Tick += CountdownTimer_Tick;

            Loaded += WaLoginWindow_Loaded;
            Closed += async (_, _) => await StopTempServerAsync();
        }

        private async void WaLoginWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var infoAttr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            if (infoAttr != null && !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
            {
                string raw = infoAttr.InformationalVersion.Split('+')[0].Trim();
                TxtLoginVersion.Text = raw.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? $"● {raw}" : $"● v{raw}";
            }
            else
            {
                var ver = assembly.GetName().Version;
                TxtLoginVersion.Text = ver != null ? $"● v{ver.Major}.{ver.Minor}.{ver.Build}" : "● v1.0.0";
            }

            try
            {
                if (File.Exists(UserProfileFile))
                    TxtUserName.Text = File.ReadAllText(UserProfileFile).Trim();
            }
            catch { }

            var (title, tagline) = await WhatsAppAuthService.GetAdminBrandingAsync();
            TxtBrandTitle.Text = title;
            TxtBrandTagline.Text = tagline;
        }

        private void SaveUserName()
        {
            string name = TxtUserName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(UserProfileFile)!);
                File.WriteAllText(UserProfileFile, name);
            }
            catch { }
        }

        private string GetLocalLanBaseUrl()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                var ip = host.AddressList.FirstOrDefault(a =>
                    a.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(a));
                if (ip != null) return $"http://{ip}:5000";
            }
            catch { }
            return "http://localhost:5000";
        }

        // Hanya area header atas yang bisa di-drag agar input di bawah bebas dari konflik mouse
        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                try { DragMove(); } catch { }
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void TxtPhone_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnSendLink_Click(sender, e);
        }

        private void TxtManualToken_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnVerifyManual_Click(sender, e);
        }

        private async void BtnSendLink_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            SaveUserName();

            string phone = TxtPhone.Text.Trim();
            if (string.IsNullOrWhiteSpace(phone))
            {
                ShowErr("Masukkan nomor WhatsApp terlebih dahulu.");
                return;
            }

            BtnSendLink.IsEnabled = false;
            BtnSendLink.Content = "⏳ Mengecek & Mengirim WA...";
            string lanBaseUrl = GetLocalLanBaseUrl();

            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
                var resp = await http.PostAsJsonAsync("http://localhost:5000/api/auth/request-wa", new
                {
                    Phone = phone,
                    BaseUrl = lanBaseUrl,
                    AppSource = $"{TxtBrandTitle.Text} Desktop"
                });

                var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
                if (json.GetProperty("success").GetBoolean())
                {
                    _useRemoteServer = true;
                    _sessionId = json.GetProperty("sessionId").GetString() ?? "";
                    string custName = json.GetProperty("customerName").GetString() ?? "Pelanggan";
                    ShowWaiting(custName);
                    return;
                }
                ShowErr(json.GetProperty("message").GetString() ?? "Nomor belum terdaftar.");
            }
            catch
            {
                await EnsureTempAuthServerAsync();
                var res = await WhatsAppAuthService.RequestLoginLinkAsync(phone, lanBaseUrl, $"{TxtBrandTitle.Text} Desktop");
                if (res.Success)
                {
                    _useRemoteServer = false;
                    _sessionId = res.SessionId;
                    ShowWaiting(res.CustomerName);
                }
                else
                {
                    ShowErr(res.Message);
                }
            }
            finally
            {
                BtnSendLink.IsEnabled = true;
                BtnSendLink.Content = "📩 Kirim Ulang Link Verifikasi";
            }
        }

        private async Task EnsureTempAuthServerAsync()
        {
            if (_tempAuthServer != null) return;
            try
            {
                var builder = WebApplication.CreateBuilder();
                builder.WebHost.UseUrls("http://0.0.0.0:5000");
                _tempAuthServer = builder.Build();
                _tempAuthServer.MapGet("/api/auth/verify", (string token) =>
                {
                    var res = WhatsAppAuthService.VerifyToken(token);
                    string title = res.Valid ? "✅ Verifikasi Berhasil!" : "❌ Link Tidak Valid";
                    string color = res.Valid ? "#00FF66" : "#FF5252";
                    string sub = res.Valid ? "Silakan kembali ke Aplikasi Desktop Smart Home Anda." : res.Message;
                    return Results.Content($@"
                        <html><body style='margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#051330;color:#fff;font-family:Segoe UI,sans-serif;'>
                        <div style='background:#0C1D38;border:2px solid {color};border-radius:20px;padding:30px;text-align:center;max-width:380px;'>
                        <h2 style='color:{color};'>{title}</h2><p style='color:#CFE6FF;'>{sub}</p></div></body></html>", "text/html");
                });
                await _tempAuthServer.StartAsync();
            }
            catch
            {
                _tempAuthServer = null;
            }
        }

        private async Task StopTempServerAsync()
        {
            _pollTimer.Stop();
            _countdownTimer.Stop();
            if (_tempAuthServer != null)
            {
                try { await _tempAuthServer.StopAsync(); await _tempAuthServer.DisposeAsync(); } catch { }
                _tempAuthServer = null;
            }
        }

        private void ShowWaiting(string customerName)
        {
            WaitPanel.Visibility = Visibility.Visible;
            TxtWaitStatus.Text = $"Halo {customerName}, link verifikasi telah dikirim ke WA Anda. Klik link tersebut atau masukkan Kode Token:";

            StepPill1.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#AA0E2248"));
            StepPill1.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3038C8FF"));
            TxtStep1.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));

            StepPill2.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2500E5FF"));
            StepPill2.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9000F0FF"));
            TxtStep2.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F0FF"));

            _countdownSeconds = 300;
            UpdateCountdownLabel();
            _countdownTimer.Start();
            _pollTimer.Start();
        }

        private void CountdownTimer_Tick(object? sender, EventArgs e)
        {
            _countdownSeconds--;
            if (_countdownSeconds <= 0)
            {
                _countdownSeconds = 0;
                _countdownTimer.Stop();
            }
            UpdateCountdownLabel();
        }

        private void UpdateCountdownLabel()
        {
            int m = _countdownSeconds / 60;
            int s = _countdownSeconds % 60;
            TxtCountdown.Text = $"{m:00}:{s:00}";
        }

        private async void PollTimer_Tick(object? sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_sessionId)) return;

            if (_useRemoteServer)
            {
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                    var st = await http.GetFromJsonAsync<JsonElement>($"http://localhost:5000/api/auth/status?sessionId={_sessionId}");
                    if (st.GetProperty("verified").GetBoolean())
                    {
                        await FinishLoginAsync(
                            st.GetProperty("customerName").GetString() ?? "",
                            st.GetProperty("phone").GetString() ?? "");
                    }
                    else if (st.GetProperty("expired").GetBoolean())
                    {
                        _pollTimer.Stop();
                        ShowErr("Link sudah kadaluarsa. Silakan kirim ulang.");
                    }
                }
                catch { }
            }
            else
            {
                var st = WhatsAppAuthService.GetSessionStatus(_sessionId);
                if (st.IsVerified)
                    await FinishLoginAsync(st.CustomerName, st.Phone);
                else if (st.IsExpired)
                {
                    _pollTimer.Stop();
                    ShowErr("Link sudah kadaluarsa. Silakan kirim ulang.");
                }
            }
        }

        private async void BtnVerifyManual_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            string token = TxtManualToken.Text.Trim();
            if (string.IsNullOrWhiteSpace(token)) return;

            if (_useRemoteServer)
            {
                try
                {
                    using var http = new HttpClient();
                    var resp = await http.PostAsJsonAsync("http://localhost:5000/api/auth/verify-code", new { Token = token });
                    var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
                    if (json.GetProperty("success").GetBoolean())
                    {
                        await FinishLoginAsync(
                            json.GetProperty("customerName").GetString() ?? "",
                            json.GetProperty("phone").GetString() ?? "");
                    }
                    else ShowErr(json.GetProperty("message").GetString() ?? "Token salah!");
                }
                catch { ShowErr("Gagal menghubungi server."); }
            }
            else
            {
                var res = WhatsAppAuthService.VerifyToken(token);
                if (res.Valid && res.Session != null)
                    await FinishLoginAsync(res.Session.CustomerName, res.Session.Phone);
                else
                    ShowErr(res.Message);
            }
        }

        private void TabWa_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            PanelLoginWa.Visibility = Visibility.Visible;
            PanelLoginPass.Visibility = Visibility.Collapsed;

            BtnTabWa.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0077FF"));
            BtnTabWa.Foreground = Brushes.White;
            BtnTabWa.FontWeight = FontWeights.Bold;

            BtnTabPass.Background = Brushes.Transparent;
            BtnTabPass.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));
            BtnTabPass.FontWeight = FontWeights.SemiBold;

            Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(TxtPhone)), DispatcherPriority.Loaded);
        }

        private void TabPass_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            PanelLoginWa.Visibility = Visibility.Collapsed;
            PanelLoginPass.Visibility = Visibility.Visible;

            BtnTabPass.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0077FF"));
            BtnTabPass.Foreground = Brushes.White;
            BtnTabPass.FontWeight = FontWeights.Bold;

            BtnTabWa.Background = Brushes.Transparent;
            BtnTabWa.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));
            BtnTabWa.FontWeight = FontWeights.SemiBold;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isPasswordVisible) Keyboard.Focus(TxtPasswordVisible);
                else Keyboard.Focus(TxtPassword);
            }), DispatcherPriority.Loaded);
        }

        private void TxtPassword_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_isPasswordVisible)
            {
                TxtPassPlaceholder.Visibility = string.IsNullOrEmpty(TxtPassword.Password) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void TxtPasswordVisible_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isPasswordVisible)
            {
                TxtPassword.Password = TxtPasswordVisible.Text;
                TxtPassPlaceholder.Visibility = string.IsNullOrEmpty(TxtPasswordVisible.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void BtnTogglePass_Click(object sender, RoutedEventArgs e)
        {
            _isPasswordVisible = !_isPasswordVisible;
            if (_isPasswordVisible)
            {
                TxtPasswordVisible.Text = TxtPassword.Password;
                TxtPassword.Visibility = Visibility.Collapsed;
                TxtPasswordVisible.Visibility = Visibility.Visible;
                BtnTogglePass.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F0FF"));
                Keyboard.Focus(TxtPasswordVisible);
                TxtPasswordVisible.CaretIndex = TxtPasswordVisible.Text.Length;
            }
            else
            {
                TxtPassword.Password = TxtPasswordVisible.Text;
                TxtPasswordVisible.Visibility = Visibility.Collapsed;
                TxtPassword.Visibility = Visibility.Visible;
                BtnTogglePass.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));
                Keyboard.Focus(TxtPassword);
            }
        }

        private void TxtPassword_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnLoginPass_Click(sender, e);
        }

        private async void BtnLoginPass_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            SaveUserName();

            string pass = _isPasswordVisible ? TxtPasswordVisible.Text.Trim() : TxtPassword.Password.Trim();
            string savedPass = "123456";

            if (pass != savedPass)
            {
                ShowErr("Password salah! (Default awal: 123456)");
                return;
            }

            string customUser = TxtUserName.Text.Trim();
            var (title, _) = await WhatsAppAuthService.GetAdminBrandingAsync();
            await FinishLoginAsync(!string.IsNullOrWhiteSpace(customUser) ? customUser : title, "");
        }

        private async Task FinishLoginAsync(string name, string phone)
        {
            await StopTempServerAsync();
            string customUser = TxtUserName.Text.Trim();
            AuthenticatedName = !string.IsNullOrWhiteSpace(customUser) ? customUser : name;
            AuthenticatedPhone = phone;
            DialogResult = true;
            Close();
        }

        private void ShowErr(string msg)
        {
            TxtError.Text = $"⚠️ {msg}";
            ErrorBox.Visibility = Visibility.Visible;
        }
    }
}