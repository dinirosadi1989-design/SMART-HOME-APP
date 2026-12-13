using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;

namespace SMART_HOME.Views
{
    public partial class AdminMasterView : Window
    {
        public AdminMasterView()
        {
            InitializeComponent();
        }

        // 1. Membuka Form Data Pelanggan & WiFi
        private void MenuCustomer_Click(object sender, RoutedEventArgs e)
        {
            var customerWin = new CustomerManagementWindow();
            customerWin.Show();
        }

        // 2. Membuka Form Hardware, Price List & Wiring Diagram
        private void MenuHardware_Click(object sender, RoutedEventArgs e)
        {
            var hwWin = new HardwareManagementWindow();
            hwWin.Show();
        }

        // 3. Membuka Form Manajemen Update & Live Preview Aplikasi
        private void MenuUpdate_Click(object sender, RoutedEventArgs e)
        {
            var appWin = new AppVersionManagementWindow();
            appWin.Show();
        }

        // 4. Membuka Form Distribusi Link WA & Email
        private void MenuDistribution_Click(object sender, RoutedEventArgs e)
        {
            var distWin = new ClientAppDistributionWindow();
            distWin.Show();
        }

        // 5. Membuka / Test Aplikasi Desktop Utama (MainWindow)
        private void MenuDesktopApp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Cek apakah MainWindow sudah terbuka agar tidak duplikat (menghindari bentrok port COM/Server)
                var existingMain = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
                if (existingMain != null)
                {
                    if (existingMain.WindowState == WindowState.Minimized)
                        existingMain.WindowState = WindowState.Normal;

                    existingMain.Activate();
                }
                else
                {
                    var mainWin = new MainWindow();
                    mainWin.Show();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal membuka MainWindow: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // 6. Tombol Preview Web Pelanggan (Buka Browser Lokal)
        private void BtnPreviewWeb_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("http://localhost:5000") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal membuka preview web: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}