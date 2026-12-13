using SMART_HOME.Services;
using System.Linq;
using System.Windows;
using System.Net.Http;
using System.Net.Http.Json;

namespace SMART_HOME
{
    public partial class MainWindow : Window
    {
        private bool _updateChecked = false;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // 1. Terapkan Nama Rumah & Tagline dinamis dari Admin ke HeaderView
            var (adminTitle, adminTagline) = await WhatsAppAuthService.GetAdminBrandingAsync();
            ApplyBrandingToDataContext(adminTitle, adminTagline);

            // Sinkronkan juga ke SMART_HOME.Server (:5000) agar Web & HP ikut berubah jadi "Smart Control Home"
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = System.TimeSpan.FromSeconds(2) };
                await http.PostAsJsonAsync("http://localhost:5000/api/branding", new
                {
                    HouseTitle = adminTitle,
                    HouseTagline = adminTagline
                });
            }
            catch { }

            if (_updateChecked) return;
            _updateChecked = true;

            // 2. Cek pembaruan & tampilkan UpdateNotificationWindow di atas MainWindow
            await App.CheckForUpdatesAsync(this);
        }

        private void ApplyBrandingToDataContext(string title, string tagline)
        {
            if (DataContext == null || string.IsNullOrWhiteSpace(title)) return;

            var type = DataContext.GetType();
            var propTitle = type.GetProperty("HouseTitle");
            if (propTitle != null && propTitle.CanWrite)
                propTitle.SetValue(DataContext, title);

            var propTagline = type.GetProperty("HouseTagline");
            if (propTagline != null && propTagline.CanWrite)
                propTagline.SetValue(DataContext, tagline);
        }

        public static void LaunchWithLogin(Window? owner = null)
        {
            var existingMain = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
            if (existingMain != null)
            {
                if (existingMain.WindowState == WindowState.Minimized)
                    existingMain.WindowState = WindowState.Normal;
                existingMain.Activate();
                return;
            }

            var loginWin = new Views.WaLoginWindow();
            if (owner != null && owner.IsVisible)
                loginWin.Owner = owner;

            if (loginWin.ShowDialog() == true)
            {
                var mainWin = new MainWindow();
                mainWin.Show();
            }
        }
    }
}