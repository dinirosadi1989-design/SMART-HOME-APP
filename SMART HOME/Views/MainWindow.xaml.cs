using System.Windows;

namespace SMART_HOME
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            // CATATAN:
            // Web server (Port 5000) sekarang sudah berjalan mandiri di project SMART_HOME.Server.
            // Aplikasi Desktop ini sekarang terhubung otomatis lewat MqttSyncService.
        }
    }
}