using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace SMART_HOME.Mobile
{
    public partial class MainPage : ContentPage
    {
        private const string ServerUrlKey = "SmartHome_ServerUrl_v4";
        private const string StandaloneUrl = "http://127.0.0.1:18080/index.html";
        private const string DefaultTailscaleUrl = "http://100.110.118.47:5000";
        private const string GitHubReleasesApi = "https://api.github.com/repos/dinirosadi1989-design/SMART-HOME-APP/releases/latest";

        private static TcpListener? _embeddedServer;
        private static CancellationTokenSource? _serverCts;
        private bool _hasCheckedUpdate = false;
        private CancellationTokenSource? _navTimeoutCts;

        public MainPage()
        {
            InitializeComponent();

            // Pastikan sudah ada using di paling atas file:
            // using Microsoft.Maui.ApplicationModel;

            // Taruh di dalam constructor MainPage() setelah InitializeComponent();
            // Ganti "myWebView" sesuai nama x:Name WebView Anda di MainPage.xaml

            SmartHomeWebView.Navigated += async (s, e) =>
            {
                try
                {
                    // Ambil versi langsung dari <ApplicationDisplayVersion> di .csproj
                    string versiDariCsproj = "v" + AppInfo.Current.VersionString;

                    // Kirim otomatis ke fungsi JavaScript di index.html
                    await SmartHomeWebView.EvaluateJavaScriptAsync(
                        $"if(window.setNativeAndroidVersion) window.setNativeAndroidVersion('{versiDariCsproj}');"
                    );
                }
                catch { }
            };

            // Tangani klik download APK agar otomatis dibuka di Browser Chrome HP (Anti Mental ke Login)
            SmartHomeWebView.Navigating += async (s, e) =>
            {
                if (e.Url.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) ||
                    e.Url.Contains("github.com/dinirosadi1989-design", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    await Launcher.Default.OpenAsync(new Uri(e.Url));
                }
            };

            // 1. Jalankan server internal mandiri di HP
            StartEmbeddedMobileServer();

            // 2. Bersihkan paksa sisa IP 100.110. dan 192.168. agar HP tidak pernah tertahan ke laptop
            Preferences.Remove("SmartHome_ServerUrl_v2");
            Preferences.Remove("SmartHome_ServerUrl_v3");

            string savedUrl = Preferences.Get(ServerUrlKey, StandaloneUrl);
            if (string.IsNullOrWhiteSpace(savedUrl) ||
                savedUrl.Contains("100.110.") ||
                savedUrl.Contains("192.168.") ||
                savedUrl.Contains(":5000"))
            {
                savedUrl = StandaloneUrl;
                Preferences.Set(ServerUrlKey, StandaloneUrl);
            }

            EntryServerUrl.Text = savedUrl;
            LoadServerUrl(savedUrl);
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            if (!_hasCheckedUpdate)
            {
                _hasCheckedUpdate = true;
                await Task.Delay(2000);
                await CheckAppUpdateAsync();
            }
        }

        private async Task CheckAppUpdateAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("SMART-HOME-Mobile");
                string json = await http.GetStringAsync(GitHubReleasesApi);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string tagName = root.GetProperty("tag_name").GetString() ?? "";
                string cleanVer = tagName.TrimStart('v', 'V');

                string apkUrl = "";
                if (root.TryGetProperty("assets", out var assets))
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        string name = asset.GetProperty("name").GetString() ?? "";
                        if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                        {
                            apkUrl = asset.GetProperty("browser_download_url").GetString() ?? "";
                            break;
                        }
                    }
                }

                if (Version.TryParse(cleanVer, out var latestVer) &&
                    Version.TryParse(AppInfo.Current.VersionString, out var currentVer) &&
                    latestVer > currentVer &&
                    !string.IsNullOrWhiteSpace(apkUrl))
                {
                    await MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        bool mauUpdate = await DisplayAlert(
                            $"🔔 Pembaruan Tersedia ({tagName})",
                            $"Versi di HP: v{AppInfo.Current.VersionString}\nVersi terbaru: {tagName}\n\nUnduh APK terbaru sekarang?",
                            "Update Sekarang",
                            "Nanti");

                        if (mauUpdate)
                        {
                            await Launcher.Default.OpenAsync(new Uri(apkUrl));
                        }
                    });
                }
            }
            catch { }
        }

        private static void StartEmbeddedMobileServer()
        {
            if (_embeddedServer != null) return;

            try
            {
                _serverCts = new CancellationTokenSource();
                _embeddedServer = new TcpListener(IPAddress.Loopback, 18080);
                _embeddedServer.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _embeddedServer.Start();

                _ = Task.Run(async () =>
                {
                    while (!_serverCts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            var client = await _embeddedServer.AcceptTcpClientAsync(_serverCts.Token);
                            _ = Task.Run(() => HandleHttpRequestAsync(client));
                        }
                        catch { break; }
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Embedded server error: {ex.Message}");
            }
        }

        private static async Task HandleHttpRequestAsync(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                using (var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true))
                {
                    string? requestLine = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(requestLine)) return;

                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }

                    string[] parts = requestLine.Split(' ');
                    string rawPath = parts.Length > 1 ? parts[1] : "/";

                    int qIdx = rawPath.IndexOf('?');
                    if (qIdx >= 0) rawPath = rawPath[..qIdx];

                    if (rawPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] jsonBody = Encoding.UTF8.GetBytes("{\"standalone\":true}");
                        string hdr = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {jsonBody.Length}\r\nConnection: close\r\n\r\n";
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(hdr));
                        await stream.WriteAsync(jsonBody);
                        await stream.FlushAsync();
                        return;
                    }

                    if (rawPath == "/" || string.IsNullOrWhiteSpace(rawPath))
                        rawPath = "/index.html";

                    string assetPath = "wwwroot/" + rawPath.Replace("\\", "/").TrimStart('/');

                    try
                    {
                        using var assetStream = await FileSystem.OpenAppPackageFileAsync(assetPath);
                        using var ms = new MemoryStream();
                        await assetStream.CopyToAsync(ms);
                        byte[] body = ms.ToArray();

                        string contentType = GetMimeType(assetPath);
                        string header = $"HTTP/1.1 200 OK\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n";
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
                        await stream.WriteAsync(body);
                        await stream.FlushAsync();
                    }
                    catch
                    {
                        string errHtml = "<h3>Memuat Smart Home...</h3>";
                        byte[] errBytes = Encoding.UTF8.GetBytes(errHtml);
                        string header = $"HTTP/1.1 404 Not Found\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {errBytes.Length}\r\nConnection: close\r\n\r\n";
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
                        await stream.WriteAsync(errBytes);
                        await stream.FlushAsync();
                    }
                }
            }
            catch { }
        }

        private static string GetMimeType(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext switch
            {
                ".html" or ".htm" => "text/html; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".js" => "application/javascript; charset=utf-8",
                ".json" => "application/json; charset=utf-8",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".svg" => "image/svg+xml",
                _ => "application/octet-stream"
            };
        }

        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
#if ANDROID
            ConfigureAndroidWebView();
            SmartHomeWebView.HandlerChanged += (s, e) => ConfigureAndroidWebView();
#endif
        }

#if ANDROID
        private void ConfigureAndroidWebView()
        {
            if (SmartHomeWebView.Handler?.PlatformView is Android.Webkit.WebView androidWeb)
            {
                var settings = androidWeb.Settings;
                settings.JavaScriptEnabled = true;
                settings.DomStorageEnabled = true;
                settings.DatabaseEnabled = true;
                settings.MediaPlaybackRequiresUserGesture = false;
                settings.MixedContentMode = Android.Webkit.MixedContentHandling.AlwaysAllow;
                settings.AllowFileAccess = true;
                settings.AllowContentAccess = true;
            }
        }
#endif

        private void LoadServerUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) url = StandaloneUrl;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                url = "http://" + url;
            }

            LblConnectingUrl.Text = (url == StandaloneUrl) ? "Mode Mandiri (Internet Cloud)" : url;
            LoadingOverlay.IsVisible = true;
            ServerSettingsOverlay.IsVisible = false;

            // Batas waktu: jika dalam 3 detik belum tembus, otomatis sembunyikan layar loading!
            _navTimeoutCts?.Cancel();
            _navTimeoutCts = new CancellationTokenSource();
            var token = _navTimeoutCts.Token;
            Task.Delay(3000, token).ContinueWith(t =>
            {
                if (!t.IsCanceled)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        LoadingOverlay.IsVisible = false;
                    });
                }
            });

            SmartHomeWebView.Source = url;
        }

        private void OnWebNavigating(object sender, WebNavigatingEventArgs e)
        {
            LoadingOverlay.IsVisible = true;
        }

        private void OnWebNavigated(object sender, WebNavigatedEventArgs e)
        {
            _navTimeoutCts?.Cancel();
            LoadingOverlay.IsVisible = false;

            if (e.Result != WebNavigationResult.Success && EntryServerUrl.Text != StandaloneUrl)
            {
                Preferences.Set(ServerUrlKey, StandaloneUrl);
                EntryServerUrl.Text = StandaloneUrl;
                LoadServerUrl(StandaloneUrl);
            }
        }

        private void OnCancelLoadingClicked(object sender, EventArgs e)
        {
            _navTimeoutCts?.Cancel();
            LoadingOverlay.IsVisible = false;
            Preferences.Set(ServerUrlKey, StandaloneUrl);
            EntryServerUrl.Text = StandaloneUrl;
            SmartHomeWebView.Source = StandaloneUrl;
        }

        private void OnOpenServerSettingsTapped(object sender, TappedEventArgs e)
        {
            LblErrorNote.Text = $"Mode Mandiri (Internal HP): {StandaloneUrl}";
            ServerSettingsOverlay.IsVisible = true;
        }

        private void OnPresetLocalClicked(object sender, EventArgs e)
        {
            EntryServerUrl.Text = StandaloneUrl;
        }

        private void OnPresetTailscaleClicked(object sender, EventArgs e)
        {
            EntryServerUrl.Text = DefaultTailscaleUrl;
        }

        private void OnCloseSettingsClicked(object sender, EventArgs e)
        {
            ServerSettingsOverlay.IsVisible = false;
        }

        private void OnConnectServerClicked(object sender, EventArgs e)
        {
            string url = EntryServerUrl.Text?.Trim() ?? StandaloneUrl;
            Preferences.Set(ServerUrlKey, url);
            LoadServerUrl(url);
        }

        protected override bool OnBackButtonPressed()
        {
            if (ServerSettingsOverlay.IsVisible)
            {
                ServerSettingsOverlay.IsVisible = false;
                return true;
            }

            if (SmartHomeWebView.CanGoBack)
            {
                SmartHomeWebView.GoBack();
                return true;
            }

            return base.OnBackButtonPressed();
        }
    }
}