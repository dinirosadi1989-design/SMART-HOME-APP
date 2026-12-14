using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SMART_HOME.Services;
using System;
using System.Net.Http;
using System.Net.Http.Json;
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
        private WebApplication? _tempAuthServer;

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
            // 1. Tampilkan versi aplikasi secara dinamis
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            TxtLoginVersion.Text = ver != null ? $"● v{ver.Major}.{ver.Minor}.{ver.Build}" : "● v1.0.5";

            // 2. Muat Nama Rumah & Tagline dinamis dari pengaturan Admin
            var (title, tagline) = await WhatsAppAuthService.GetAdminBrandingAsync();
            TxtBrandTitle.Text = title;
            TxtBrandTagline.Text = tagline;
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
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
            string phone = TxtPhone.Text.Trim();
            if (string.IsNullOrWhiteSpace(phone))
            {
                ShowErr("Masukkan nomor WhatsApp terlebih dahulu.");
                return;
            }

            BtnSendLink.IsEnabled = false;
            BtnSendLink.Content = "⏳ Mengecek Admin & Mengirim WA...";

            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var resp = await http.PostAsJsonAsync("http://localhost:5000/api/auth/request-wa", new
                {
                    Phone = phone,
                    BaseUrl = "http://localhost:5000",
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
                var res = await WhatsAppAuthService.RequestLoginLinkAsync(phone, "http://localhost:5000", $"{TxtBrandTitle.Text} Desktop");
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
                    string msg = res.Valid ? "✅ Verifikasi Berhasil! Silakan kembali ke Aplikasi Desktop." : $"❌ {res.Message}";
                    return Results.Content($"<html><body style='background:#051330;color:#fff;font-family:sans-serif;text-align:center;padding-top:80px;'><h2>{msg}</h2></body></html>", "text/html");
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
            TxtWaitStatus.Text = $"Halo {customerName}, link verifikasi telah dikirim ke WA Anda. Klik link tersebut untuk masuk otomatis (atau masukkan Kode Token):";

            // Aktifkan indikator Step 2
            StepPill1.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CC0E2248"));
            StepPill1.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4038C8FF"));
            TxtStep1.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9EC5F8"));

            StepPill2.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2800E5FF"));
            StepPill2.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F0FF"));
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

        private void TabWa_Click(object sender, MouseButtonEventArgs e)
        {
            PanelLoginWa.Visibility = Visibility.Visible;
            PanelLoginPass.Visibility = Visibility.Collapsed;
            TabWaBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0077FF"));
            ((TextBlock)TabWaBorder.Child).Foreground = Brushes.White;
            ((TextBlock)TabWaBorder.Child).FontWeight = FontWeights.Black;
            TabPassBorder.Background = Brushes.Transparent;
            ((TextBlock)TabPassBorder.Child).Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));
            ((TextBlock)TabPassBorder.Child).FontWeight = FontWeights.Bold;
        }

        private void TabPass_Click(object sender, MouseButtonEventArgs e)
        {
            PanelLoginWa.Visibility = Visibility.Collapsed;
            PanelLoginPass.Visibility = Visibility.Visible;
            TabPassBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0077FF"));
            ((TextBlock)TabPassBorder.Child).Foreground = Brushes.White;
            ((TextBlock)TabPassBorder.Child).FontWeight = FontWeights.Black;
            TabWaBorder.Background = Brushes.Transparent;
            ((TextBlock)TabWaBorder.Child).Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8EB1DC"));
            ((TextBlock)TabWaBorder.Child).FontWeight = FontWeights.Bold;
        }

        private void TxtPassword_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnLoginPass_Click(sender, e);
        }

        private async void BtnLoginPass_Click(object sender, RoutedEventArgs e)
        {
            ErrorBox.Visibility = Visibility.Collapsed;
            string pass = TxtPassword.Password.Trim();
            string savedPass = "123456";

            if (pass != savedPass)
            {
                ShowErr("Password salah! (Default awal: 123456)");
                return;
            }

            var (title, tagline) = await WhatsAppAuthService.GetAdminBrandingAsync();
            await FinishLoginAsync(title, "");
        }

        private async Task FinishLoginAsync(string name, string phone)
        {
            await StopTempServerAsync();
            AuthenticatedName = name;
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