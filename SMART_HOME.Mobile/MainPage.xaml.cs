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
        private const string DefaultTailscaleUrl = "http://100.110.118.47:5000";

        // Cek pembaruan APK langsung dari GitHub Releases Anda
        private const string GitHubReleasesApi = "https://api.github.com/repos/dinirosadi1989-design/SMART-HOME-APP/releases/latest";

        private static TcpListener? _embeddedServer;
        private static CancellationTokenSource? _serverCts;
        private bool _hasCheckedUpdate = false;
        private string _currentTargetUrl = StandaloneUrl;

        public MainPage()
        {
            InitializeComponent();

            // Nyalakan Mini Server Lokal di dalam HP agar tidak bergantung pada Desktop
            StartEmbeddedMobileServer();

            // Default selalu memakai Mode Mandiri di HP (tidak tergantung Server Laptop)
            string savedUrl = Preferences.Get(ServerUrlKey, StandaloneUrl);
            if (string.IsNullOrWhiteSpace(savedUrl) || savedUrl.Contains("192.168."))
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
                await Task.Delay(1500);
                await CheckAppUpdateAsync();
            }
        }

        private async Task CheckAppUpdateAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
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
                            $"Versi di HP: v{AppInfo.Current.VersionString}\nVersi terbaru: {tagName}\n\nUnduh dan pasang APK terbaru sekarang?",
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
                // Abaikan jika offline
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

                    // Beritahu index.html bahwa aplikasi berjalan dalam Mode Standalone (tanpa server laptop)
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

            _currentTargetUrl = url;
            LblConnectingUrl.Text = url == StandaloneUrl
                ? "Mode Mandiri (Tanpa Server Laptop)"
                : url;

            LoadingOverlay.IsVisible = true;
            ServerSettingsOverlay.IsVisible = false;
            SmartHomeWebView.Source = url;
        }

        private void OnWebNavigating(object sender, WebNavigatingEventArgs e)
        {
            if (e.Url == _currentTargetUrl)
                LoadingOverlay.IsVisible = true;
        }

        private void OnWebNavigated(object sender, WebNavigatedEventArgs e)
        {
            LoadingOverlay.IsVisible = false;

            // Jika gagal terhubung ke Server Laptop (laptop mati), otomatis pindah ke Mode Mandiri Standalone!
            if (e.Result != WebNavigationResult.Success && _currentTargetUrl != StandaloneUrl)
            {
                Preferences.Set(ServerUrlKey, StandaloneUrl);
                EntryServerUrl.Text = StandaloneUrl;
                LoadServerUrl(StandaloneUrl);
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