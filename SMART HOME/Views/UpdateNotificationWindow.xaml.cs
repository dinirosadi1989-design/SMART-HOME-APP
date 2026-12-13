using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace SMART_HOME.Views
{
    public partial class UpdateNotificationWindow : Window
    {
        private readonly Func<UpdateNotificationWindow, Task> _onStartUpdate;
        private bool _isDownloading = false;

        public UpdateNotificationWindow(
            string currentVersion,
            string latestVersion,
            string releaseMeta,
            Func<UpdateNotificationWindow, Task> onStartUpdate)
        {
            InitializeComponent();

            TxtCurrentVer.Text = currentVersion;
            TxtLatestVer.Text = latestVersion;
            TxtReleaseMeta.Text = releaseMeta;
            _onStartUpdate = onStartUpdate;
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                DragMove();
        }

        private void BtnLater_Click(object sender, RoutedEventArgs e)
        {
            if (!_isDownloading)
                Close();
        }

        private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
        {
            _isDownloading = true;
            BtnClose.IsEnabled = false;
            BtnClose.Opacity = 0.4;
            ActionButtonsGrid.Visibility = Visibility.Collapsed;
            TxtError.Visibility = Visibility.Collapsed;
            ProgressPanel.Visibility = Visibility.Visible;
            TxtSubHeader.Text = "Sedang memperbarui aplikasi, mohon tunggu...";

            await _onStartUpdate(this);
        }

        public void UpdateProgress(double percent, string statusText, string detailText)
        {
            Dispatcher.Invoke(() =>
            {
                DownloadProgressBar.Value = Math.Max(0, Math.Min(100, percent));
                TxtProgressStatus.Text = statusText;
                TxtProgressDetail.Text = detailText;
            });
        }

        public void ShowError(string message)
        {
            Dispatcher.Invoke(() =>
            {
                _isDownloading = false;
                BtnClose.IsEnabled = true;
                BtnClose.Opacity = 1.0;
                TxtError.Text = $"⚠️ {message}";
                TxtError.Visibility = Visibility.Visible;
                TxtProgressStatus.Text = "Pembaruan gagal";
                BtnUpdateNow.Content = "↻ Coba Lagi";
                ActionButtonsGrid.Visibility = Visibility.Visible;
            });
        }
    }
}