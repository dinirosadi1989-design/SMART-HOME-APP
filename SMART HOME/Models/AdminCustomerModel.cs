using System;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace SMART_HOME.Models
{
    public class AdminCustomerProject
    {
        // ==================== DATA UTAMA PROYEK ====================
        public string ProjectCode { get; set; } = "PRJ-" + Guid.NewGuid().ToString("N")[..5].ToUpper();
        public string CustomerName { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string ServiceType { get; set; } = "Smart Home IoT Otomatisasi Lengkap";

        // ==================== TOKEN FONNTE PER PELANGGAN ====================
        public string FonnteToken { get; set; } = string.Empty;

        // Kompatibilitas dengan modul lama
        public string WifiSSID { get; set; } = string.Empty;
        public string WifiPassword { get; set; } = string.Empty;

        public string ControllerDevice { get; set; } = "ESP32 8-Relay Module";
        public string InstalledAppVersion { get; set; } = "1.2.0";
        public string ProjectStatus { get; set; } = "Selesai & Aktif";

        // ==================== TANGGAL PASANG ====================
        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime? FinishDate { get; set; } = DateTime.Today;

        // Diberi { get; set; } agar aman dari crash InvalidOperationException pada DataGrid WPF
        [JsonIgnore]
        public string StartDateDisplay
        {
            get => StartDate.ToString("dd MMM yyyy");
            set { }
        }

        [JsonIgnore]
        public string FinishDateDisplay
        {
            get => FinishDate.HasValue ? FinishDate.Value.ToString("dd MMM yyyy") : "-";
            set { }
        }

        // ==================== WARNA BADGE UI (DI-IGNORE DARI JSON) ====================
        [JsonIgnore]
        public SolidColorBrush StatusBadgeColor
        {
            get
            {
                return ProjectStatus switch
                {
                    "Selesai & Aktif" => new SolidColorBrush(Color.FromArgb(40, 28, 200, 138)),    // Hijau Transparan
                    "Sedang Dikerjakan" => new SolidColorBrush(Color.FromArgb(40, 246, 194, 62)), // Kuning Transparan
                    "Menunggu Instalasi" => new SolidColorBrush(Color.FromArgb(40, 231, 74, 59)), // Merah Transparan
                    _ => new SolidColorBrush(Color.FromArgb(40, 78, 115, 223))                     // Biru Transparan
                };
            }
        }

        [JsonIgnore]
        public SolidColorBrush StatusTextColor
        {
            get
            {
                return ProjectStatus switch
                {
                    "Selesai & Aktif" => new SolidColorBrush(Color.FromRgb(28, 200, 138)),    // Hijau
                    "Sedang Dikerjakan" => new SolidColorBrush(Color.FromRgb(246, 194, 62)), // Kuning
                    "Menunggu Instalasi" => new SolidColorBrush(Color.FromRgb(231, 74, 59)), // Merah
                    _ => new SolidColorBrush(Color.FromRgb(78, 115, 223))                     // Biru
                };
            }
        }
    }

    public class AppUpdateConfig
    {
        public string LatestVersion { get; set; } = "1.2.0";
        public string DownloadUrl { get; set; } = "http://localhost:5000/updates/app.apk";
        public string Changelog { get; set; } = "Pembaruan sistem.";
        public bool ForceUpdate { get; set; } = false;
    }
}