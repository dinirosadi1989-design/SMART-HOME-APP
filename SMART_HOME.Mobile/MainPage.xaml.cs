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
        private const string ServerUrlKey = "SmartHome_ServerUrl_v2";
        private const string StandaloneUrl = "http://127.0.0.1:18080/index.html";
        private const string DefaultLocalUrl = "http://192.168.43.156:5000";
        private const string DefaultTailscaleUrl = "http://100.110.118.47:5000";

        // Link pengecek versi aplikasi (Online 24 jam via GitHub Pages Anda)
        private const string VersionCheckUrl = "https://dinirosadi1989-design.github.io/smart-home/version.json";

        private static TcpListener? _embeddedServer;
        private static CancellationTokenSource? _serverCts;
        private bool _hasCheckedUpdate = false;

        public MainPage()
        {
            InitializeComponent();

            // Nyalakan Mini Server Lokal di dalam HP agar tidak bergantung pada Desktop
            StartEmbeddedMobileServer();

            // Default selalu memakai Mode Mandiri di HP
            string savedUrl = Preferences.Get(ServerUrlKey, StandaloneUrl);
            if (string.IsNullOrWhiteSpace(savedUrl) || savedUrl == DefaultLocalUrl)
            {
                savedUrl = StandaloneUrl;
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
                // Tunggu UI siap sebentar, lalu cek apakah ada update APK baru
                await Task.Delay(1500);
                await CheckAppUpdateAsync();
            }
        }

        private async Task CheckAppUpdateAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                string json = await http.GetStringAsync($"{VersionCheckUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string latestVerStr = root.GetProperty("version").GetString() ?? "1.0.0";
                string apkUrl = root.GetProperty("apkUrl").GetString() ?? "";
                string notes = root.TryGetProperty("notes", out var n) ? (n.GetString() ?? "") : "";

                if (Version.TryParse(latestVerStr, out var latestVer) &&
                    Version.TryParse(AppInfo.Current.VersionString, out var currentVer) &&
                    latestVer > currentVer &&
                    !string.IsNullOrWhiteSpace(apkUrl))
                {
                    await MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        bool mauUpdate = await DisplayAlert(
                            $"🔔 Pembaruan Tersedia (v{latestVerStr})",
                            $"Versi di HP: v{AppInfo.Current.VersionString}\nVersi terbaru: v{latestVerStr}\n\nCatatan:\n{notes}\n\nUnduh dan pasang pembaruan sekarang?",
                            "Update Sekarang",
                            "Nanti");

                        if (mauUpdate)
                        {
                            await Launcher.Default.OpenAsync(new Uri(apkUrl));
                        }
                    });
                }
            }
            catch
            {
                // Abaikan diam-diam jika HP sedang offline agar aplikasi tetap jalan lancar
            }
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

                    // Endpoint API lokal dilewati saat Mode Mandiri (balas 204)
                    if (rawPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] resp = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(resp);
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
                        byte[] headerBytes = Encoding.ASCII.GetBytes(header);

                        await stream.WriteAsync(headerBytes);
                        await stream.WriteAsync(body);
                        await stream.FlushAsync();
                    }
                    catch
                    {
                        string errHtml = "<h3>File tidak ditemukan di dalam paket APK (" + assetPath + ")</h3>";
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
                ".ico" => "image/x-icon",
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

#if IOS
            if (SmartHomeWebView.Handler?.PlatformView is WebKit.WKWebView iosWeb)
            {
                iosWeb.AllowsBackForwardNavigationGestures = true;
            }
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

                // WAJIB: Izinkan koneksi HTTP + WSS/HTTPS (Mixed Content) agar MQTT Cloud jalan lancar di HP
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

            LblConnectingUrl.Text = url == StandaloneUrl
                ? "Mode Mandiri (Tanpa Server Laptop)"
                : url;

            LoadingOverlay.IsVisible = true;
            ServerSettingsOverlay.IsVisible = false;
            SmartHomeWebView.Source = url;
        }

        private void OnWebNavigating(object sender, WebNavigatingEventArgs e)
        {
            if (e.Url == EntryServerUrl.Text?.Trim())
                LoadingOverlay.IsVisible = true;
        }

        private void OnWebNavigated(object sender, WebNavigatedEventArgs e)
        {
            LoadingOverlay.IsVisible = false;

            if (e.Result != WebNavigationResult.Success)
            {
                LblErrorNote.Text = $"⚠️ Tidak dapat terhubung ke {e.Url}.\nKlik Preset Lokal untuk kembali ke Mode Mandiri ({StandaloneUrl}).";
                ServerSettingsOverlay.IsVisible = true;
            }
        }

        private void OnOpenServerSettingsTapped(object sender, TappedEventArgs e)
        {
            LblErrorNote.Text = $"Mode Mandiri (tanpa laptop): {StandaloneUrl}\nAtau isi IP Server Desktop untuk mode test:";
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