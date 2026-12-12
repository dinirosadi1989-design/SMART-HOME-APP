using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace SMART_HOME.Mobile
{
    public partial class MainPage : ContentPage
    {
        private const string ServerUrlKey = "SmartHome_ServerUrl";
        private const string DefaultLocalUrl = "http://192.168.43.156:5000";
        private const string DefaultTailscaleUrl = "http://100.110.118.47:5000";

        public MainPage()
        {
            InitializeComponent();

            string savedUrl = Preferences.Get(ServerUrlKey, DefaultLocalUrl);
            EntryServerUrl.Text = savedUrl;
            LoadServerUrl(savedUrl);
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
            if (string.IsNullOrWhiteSpace(url)) url = DefaultLocalUrl;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                url = "http://" + url;
            }

            LblConnectingUrl.Text = url;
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
                LblErrorNote.Text = $"⚠️ Tidak dapat terhubung ke {e.Url}.\nPastikan SMART_HOME.Server menyala dan HP berada di Wi-Fi yang sama (atau aktifkan Tailscale).";
                ServerSettingsOverlay.IsVisible = true;
            }
        }

        private void OnOpenServerSettingsTapped(object sender, TappedEventArgs e)
        {
            LblErrorNote.Text = "Pilih atau ubah alamat IP Server Smart Home:";
            ServerSettingsOverlay.IsVisible = true;
        }

        private void OnPresetLocalClicked(object sender, EventArgs e)
        {
            EntryServerUrl.Text = DefaultLocalUrl;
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
            string url = EntryServerUrl.Text?.Trim() ?? DefaultLocalUrl;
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