using SMART_HOME.Models;
using SMART_HOME.ViewModels;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SMART_HOME.ViewModels;

namespace SMART_HOME.Views
{
    public partial class AppVersionManagementWindow : Window
    {
        public ObservableCollection<CustomerAppDeployment> AppList { get; set; } = new();
        public ObservableCollection<CustomerLookupItem> CustomerLookup { get; set; } = new();

        private readonly string _appsDbPath = Path.Combine(AppContext.BaseDirectory, "customer_apps.json");
        private readonly string _customerDbPath = Path.Combine(AppContext.BaseDirectory, "customer_projects.json");
        private static readonly HttpClient _httpClient = new();

        private CustomerAppDeployment? _selectedApp = null;
        private bool _isWebViewInitialized = false;
        private bool _isInternalChange = false;

        public AppVersionManagementWindow()
        {
            InitializeComponent();
            LoadCustomers();
            LoadAppsData();

            // Jika sudah ada app aktif terakhir, tampilkan di form agar langsung sinkron
            var latest = AppList.Where(a => a.IsRunning).OrderByDescending(a => a.LastUpdateDate).FirstOrDefault();
            if (latest != null)
            {
                SelectDeploymentToForm(latest);
            }
            else
            {
                ClearForm();
            }

            Loaded += async (s, e) => await InitializeWebViewAsync();
        }

        public class CustomerLookupItem
        {
            public string ProjectCode { get; set; } = string.Empty;
            public string CustomerName { get; set; } = string.Empty;
            public string DisplayName => $"{CustomerName} ({ProjectCode})";
        }

        private async Task InitializeWebViewAsync()
        {
            try
            {
                if (!_isWebViewInitialized && WebPreviewControl != null)
                {
                    await WebPreviewControl.EnsureCoreWebView2Async(null);
                    _isWebViewInitialized = true;

                    WebPreviewControl.NavigationCompleted += (s, args) =>
                    {
                        if (!string.IsNullOrWhiteSpace(TxtCustomTitle.Text))
                        {
                            UpdateMockupBrowser(TxtCustomTitle.Text.Trim(), TxtCustomTagline.Text.Trim());
                        }
                    };

                    NavigatePreview(TxtWebAppUrl.Text.Trim());
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Inisialisasi WebView2: {ex.Message}");
            }
        }

        private void LoadCustomers()
        {
            CustomerLookup.Clear();
            if (File.Exists(_customerDbPath))
            {
                try
                {
                    string json = File.ReadAllText(_customerDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    if (list != null)
                    {
                        foreach (var c in list)
                        {
                            CustomerLookup.Add(new CustomerLookupItem
                            {
                                ProjectCode = c.ProjectCode,
                                CustomerName = c.CustomerName
                            });
                        }
                    }
                }
                catch { }
            }

            CmbCustomers.ItemsSource = CustomerLookup;
            if (CustomerLookup.Count > 0)
                CmbCustomers.SelectedIndex = 0;
        }

        private void LoadAppsData()
        {
            try
            {
                if (File.Exists(_appsDbPath))
                {
                    string json = File.ReadAllText(_appsDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<CustomerAppDeployment>>(json);
                    AppList = list ?? new ObservableCollection<CustomerAppDeployment>();
                }
                else
                {
                    AppList = new ObservableCollection<CustomerAppDeployment>();
                }

                DgApps.ItemsSource = AppList;
                UpdateCount();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal memuat data aplikasi: {ex.Message}");
            }
        }

        private void SaveAppsData()
        {
            try
            {
                string json = JsonSerializer.Serialize(AppList, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_appsDbPath, json);
                UpdateCount();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal menyimpan data aplikasi: {ex.Message}");
            }
        }

        private void UpdateCount()
        {
            if (TxtAppCount == null || EmptyAppState == null || DgApps == null) return;
            TxtAppCount.Text = $"{AppList.Count} Aplikasi Aktif";
            EmptyAppState.Visibility = AppList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DgApps.Visibility = AppList.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ClearForm()
        {
            _isInternalChange = true;
            _selectedApp = null;
            TxtAppId.Text = "APP-" + Guid.NewGuid().ToString("N")[..4].ToUpper();
            TxtCustomTitle.Text = "Dini's Home";
            TxtCustomTagline.Text = "Rumahku Surgaku";
            TxtAppVersion.Text = "1.2.0";
            TxtWebAppUrl.Text = "http://localhost:5000";
            TxtApkDownloadUrl.Text = "http://localhost:5000/downloads/app.apk";
            TxtReleaseNotes.Text = "Pembaruan kestabilan sistem.";
            CmbAppStatus.SelectedIndex = 0;
            DgApps.SelectedItem = null;
            _isInternalChange = false;

            UpdateLivePreviewHeader();
        }

        private void BtnClearForm_Click(object sender, RoutedEventArgs e)
        {
            ClearForm();
            NavigatePreview(TxtWebAppUrl.Text.Trim());
        }

        private void TxtBranding_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded || _isInternalChange) return;

            UpdateLivePreviewHeader();

            if (TxtCustomTitle != null && TxtCustomTagline != null)
            {
                string title = TxtCustomTitle.Text?.Trim() ?? string.Empty;
                string tagline = TxtCustomTagline.Text?.Trim() ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(title))
                {
                    UpdateMockupBrowser(title, tagline);
                }
            }
        }

        private void UpdateLivePreviewHeader()
        {
            if (LblPreviewTitle == null || LblPreviewTagline == null || TxtCustomTitle == null || TxtCustomTagline == null)
                return;

            LblPreviewTitle.Text = string.IsNullOrWhiteSpace(TxtCustomTitle.Text)
                ? "Nama Rumah"
                : TxtCustomTitle.Text.Trim();

            LblPreviewTagline.Text = string.IsNullOrWhiteSpace(TxtCustomTagline.Text)
                ? "Slogan Rumah"
                : TxtCustomTagline.Text.Trim();
        }

        private void CmbCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _isInternalChange) return;

            if (CmbCustomers.SelectedItem is CustomerLookupItem cust && _selectedApp == null)
            {
                _isInternalChange = true;
                TxtCustomTitle.Text = $"{cust.CustomerName}'s Home";
                TxtCustomTagline.Text = "Rumahku Surgaku";
                _isInternalChange = false;

                UpdateLivePreviewHeader();
                UpdateMockupBrowser(TxtCustomTitle.Text.Trim(), TxtCustomTagline.Text.Trim());
            }
        }

        private void NavigatePreview(string url)
        {
            try
            {
                if (_isWebViewInitialized && WebPreviewControl != null && !string.IsNullOrWhiteSpace(url))
                {
                    if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                    {
                        WebPreviewControl.Source = uri;
                    }
                }
            }
            catch { }
        }

        private async void UpdateMockupBrowser(string title, string tagline)
        {
            if (!IsLoaded || WebPreviewControl == null || string.IsNullOrWhiteSpace(title)) return;
            tagline = string.IsNullOrWhiteSpace(tagline) ? "Rumahku Surgaku" : tagline;

            try
            {
                if (_isWebViewInitialized && WebPreviewControl.CoreWebView2 != null)
                {
                    string cleanTitle = title.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\"", "\\\"");
                    string cleanTagline = tagline.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\"", "\\\"");

                    string jsCode = $@"
                        if (typeof window.setDynamicBranding === 'function') {{
                            window.setDynamicBranding('{cleanTitle}', '{cleanTagline}');
                        }} else {{
                            let t = document.getElementById('dashBrandTitle');
                            if (t) t.textContent = '{cleanTitle}';
                            let s = document.getElementById('dashBrandSub');
                            if (s) s.innerHTML = '{cleanTagline} <span style=""color:#FFDE43;"">♡</span>';
                            let m = document.getElementById('marqueeTitle');
                            if (m) m.textContent = '{cleanTitle} — {cleanTagline} ♡';
                        }}
                    ";

                    await WebPreviewControl.ExecuteScriptAsync(jsCode);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gagal update browser mockup: {ex.Message}");
            }
        }

        private async Task PushBrandingToServerAsync(string title, string tagline)
        {
            try
            {
                string serverBase = "http://localhost:5000";
                if (Uri.TryCreate(TxtWebAppUrl.Text.Trim(), UriKind.Absolute, out var u))
                    serverBase = u.GetLeftPart(UriPartial.Authority);

                var payload = JsonSerializer.Serialize(new
                {
                    houseTitle = string.IsNullOrWhiteSpace(title) ? "Dini's Home" : title.Trim(),
                    houseTagline = string.IsNullOrWhiteSpace(tagline) ? "Rumahku Surgaku" : tagline.Trim()
                });

                using var req = new HttpRequestMessage(HttpMethod.Post, $"{serverBase}/api/branding");
                req.Headers.Add("X-Desktop-Key", "RAHASIA_DESKTOP_DINI_2026");
                req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

                await _httpClient.SendAsync(req);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gagal push branding ke server: {ex.Message}");
            }
        }

        private void BtnReloadPreview_Click(object sender, RoutedEventArgs e)
        {
            NavigatePreview(TxtWebAppUrl.Text.Trim());
        }

        private async void BtnSaveApp_Click(object sender, RoutedEventArgs e)
        {
            if (CmbCustomers.SelectedItem is not CustomerLookupItem cust)
            {
                MessageBox.Show("Pilih pelanggan terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(TxtCustomTitle.Text))
            {
                MessageBox.Show("Nama Judul Rumah pelanggan wajib diisi!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool isRunning = CmbAppStatus.SelectedIndex == 0;
            string savedTitle = TxtCustomTitle.Text.Trim();
            string savedTagline = string.IsNullOrWhiteSpace(TxtCustomTagline.Text) ? "Rumahku Surgaku" : TxtCustomTagline.Text.Trim();

            if (_selectedApp == null)
            {
                var app = new CustomerAppDeployment
                {
                    AppId = TxtAppId.Text,
                    ProjectCode = cust.ProjectCode,
                    CustomerName = cust.CustomerName,
                    CustomAppTitle = savedTitle,
                    CustomTagline = savedTagline,
                    CurrentApkVersion = TxtAppVersion.Text.Trim(),
                    WebAppUrl = TxtWebAppUrl.Text.Trim(),
                    ApkDownloadUrl = TxtApkDownloadUrl.Text.Trim(),
                    ReleaseNotes = TxtReleaseNotes.Text.Trim(),
                    IsRunning = isRunning,
                    LastUpdateDate = DateTime.Now
                };

                AppList.Add(app);
                _selectedApp = app;
                DgApps.SelectedItem = app;
                MessageBox.Show($"Versi {app.CurrentApkVersion} untuk '{app.CustomerName}' berhasil dipublish!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                _selectedApp.ProjectCode = cust.ProjectCode;
                _selectedApp.CustomerName = cust.CustomerName;
                _selectedApp.CustomAppTitle = savedTitle;
                _selectedApp.CustomTagline = savedTagline;
                _selectedApp.CurrentApkVersion = TxtAppVersion.Text.Trim();
                _selectedApp.WebAppUrl = TxtWebAppUrl.Text.Trim();
                _selectedApp.ApkDownloadUrl = TxtApkDownloadUrl.Text.Trim();
                _selectedApp.ReleaseNotes = TxtReleaseNotes.Text.Trim();
                _selectedApp.IsRunning = isRunning;
                _selectedApp.LastUpdateDate = DateTime.Now;

                DgApps.Items.Refresh();
                MessageBox.Show("Konfigurasi aplikasi berhasil diperbarui!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            SaveAppsData();

            // Kirim langsung ke server (port 5000) & perbarui tampilan HP Preview
            await PushBrandingToServerAsync(savedTitle, savedTagline);
            UpdateMockupBrowser(savedTitle, savedTagline);
            SyncBrandingToOpenDesktopWindow(savedTitle, savedTagline);
        }

        private void BtnDeleteApp_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedApp == null)
            {
                MessageBox.Show("Pilih aplikasi dari tabel terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show($"Hapus data rilis aplikasi untuk '{_selectedApp.CustomerName}'?", "Konfirmasi", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                AppList.Remove(_selectedApp);
                SaveAppsData();
                ClearForm();
            }
        }

        private async void DgApps_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgApps.SelectedItem is CustomerAppDeployment app)
            {
                SelectDeploymentToForm(app);
                UpdateMockupBrowser(app.CustomAppTitle, app.CustomTagline);
                await PushBrandingToServerAsync(app.CustomAppTitle, app.CustomTagline);
                SyncBrandingToOpenDesktopWindow(app.CustomAppTitle, app.CustomTagline);
            }
        }

        private static void SyncBrandingToOpenDesktopWindow(string title, string tagline)
        {
            foreach (Window win in Application.Current.Windows)
            {
                if (win is MainWindow mainWin && mainWin.DataContext is MainViewModel vm)
                {
                    vm.HouseTitle = title;
                    vm.HouseTagline = tagline;
                }
            }
        }

        private void SelectDeploymentToForm(CustomerAppDeployment app)
        {
            _isInternalChange = true;
            _selectedApp = app;
            TxtAppId.Text = app.AppId;
            TxtCustomTitle.Text = app.CustomAppTitle;
            TxtCustomTagline.Text = app.CustomTagline;
            TxtAppVersion.Text = app.CurrentApkVersion;
            TxtWebAppUrl.Text = app.WebAppUrl;
            TxtApkDownloadUrl.Text = app.ApkDownloadUrl;
            TxtReleaseNotes.Text = app.ReleaseNotes;
            CmbAppStatus.SelectedIndex = app.IsRunning ? 0 : 1;

            var match = CustomerLookup.FirstOrDefault(c => c.ProjectCode == app.ProjectCode);
            if (match != null) CmbCustomers.SelectedItem = match;
            _isInternalChange = false;

            UpdateLivePreviewHeader();
        }
    }
}