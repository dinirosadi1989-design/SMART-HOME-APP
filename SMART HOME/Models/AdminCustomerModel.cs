using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace SMART_HOME.Models
{
    public class CustomerDeviceSnapshot
    {
        public string Category { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string Room { get; set; } = "";
        public string PinArduino { get; set; } = "";
        public int Watt { get; set; }
        public bool IsActive { get; set; }
        public string StatusText => IsActive ? "ON" : "OFF";
        public string StatusColor => IsActive ? "#1CC88A" : "#8A92B2";
    }

    public class AdminCustomerProject : INotifyPropertyChanged
    {

        private string _fonnteToken = "";
        public string FonnteToken
        {
            get => _fonnteToken;
            set { _fonnteToken = value; OnPropertyChanged(); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // ================= DATA TERSIMPAN DI JSON =================
        private string _projectCode = "";
        public string ProjectCode { get => _projectCode; set { _projectCode = value; OnPropertyChanged(); } }

        private string _customerName = "";
        public string CustomerName { get => _customerName; set { _customerName = value; OnPropertyChanged(); } }

        private string _phoneNumber = "";
        public string PhoneNumber { get => _phoneNumber; set { _phoneNumber = value; OnPropertyChanged(); } }

        private string _email = "";
        public string Email { get => _email; set { _email = value; OnPropertyChanged(); } }

        private string _address = "";
        public string Address { get => _address; set { _address = value; OnPropertyChanged(); } }

        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime? FinishDate { get; set; } = DateTime.Today;

        private string _serviceType = "Smart Home IoT Otomatisasi Lengkap";
        public string ServiceType { get => _serviceType; set { _serviceType = value; OnPropertyChanged(); } }

        private string _controllerDevice = "ESP32 8-Relay Module";
        public string ControllerDevice { get => _controllerDevice; set { _controllerDevice = value; OnPropertyChanged(); } }

        private string _installedAppVersion = "1.0.25";
        public string InstalledAppVersion { get => _installedAppVersion; set { _installedAppVersion = value; OnPropertyChanged(); } }

        private string _projectStatus = "Selesai & Aktif";
        public string ProjectStatus
        {
            get => _projectStatus;
            set
            {
                _projectStatus = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusBadgeColor));
                OnPropertyChanged(nameof(StatusTextColor));
            }
        }

        // === FIELD API TOKEN & KONFIGURASI RUMAH RAHASIA ===
        private string _apiToken = "";
        public string ApiToken
        {
            get => _apiToken;
            set { _apiToken = value; OnPropertyChanged(); OnPropertyChanged(nameof(ApiTokenMasked)); }
        }

        private string _mqttTopicPrefix = "dinishome/dini_rahasia_99";
        public string MqttTopicPrefix { get => _mqttTopicPrefix; set { _mqttTopicPrefix = value; OnPropertyChanged(); } }

        private string _houseTitle = "Smart Control Home";
        public string HouseTitle { get => _houseTitle; set { _houseTitle = value; OnPropertyChanged(); } }

        private int _houseCapacityWatt = 900;
        public int HouseCapacityWatt { get => _houseCapacityWatt; set { _houseCapacityWatt = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveWattDisplay)); } }

        private bool _isWaNotifEnabled = true;
        public bool IsWaNotifEnabled { get => _isWaNotifEnabled; set { _isWaNotifEnabled = value; OnPropertyChanged(); } }

        // ================= TAMPILAN COMPUTED =================
        [JsonIgnore] public string StartDateDisplay => StartDate.ToString("dd MMM yyyy");
        [JsonIgnore] public string FinishDateDisplay => FinishDate?.ToString("dd MMM yyyy") ?? "-";
        [JsonIgnore] public string ApiTokenMasked => string.IsNullOrEmpty(ApiToken) ? "-" : (ApiToken.Length > 10 ? ApiToken[..7] + "••••" + ApiToken[^4..] : ApiToken);

        [JsonIgnore]
        public string StatusBadgeColor => ProjectStatus switch
        {
            "Selesai & Aktif" => "#143A2E",
            "Sedang Dikerjakan" => "#3B2F13",
            "Menunggu Instalasi" => "#162C4E",
            _ => "#3B1D24"
        };

        [JsonIgnore]
        public string StatusTextColor => ProjectStatus switch
        {
            "Selesai & Aktif" => "#1CC88A",
            "Sedang Dikerjakan" => "#F6C23E",
            "Menunggu Instalasi" => "#36B9CC",
            _ => "#E74A3B"
        };

        // ================= STATUS REAL-TIME (TIDAK DISIMPAN KE JSON) =================
        private bool _isAppOnline;
        [JsonIgnore]
        public bool IsAppOnline
        {
            get => _isAppOnline;
            set { _isAppOnline = value; OnPropertyChanged(); OnPropertyChanged(nameof(AppOnlineLabel)); OnPropertyChanged(nameof(AppOnlineColor)); }
        }

        private bool _isEsp32Online;
        [JsonIgnore]
        public bool IsEsp32Online
        {
            get => _isEsp32Online;
            set { _isEsp32Online = value; OnPropertyChanged(); OnPropertyChanged(nameof(EspOnlineLabel)); OnPropertyChanged(nameof(EspOnlineColor)); }
        }

        private string _onlineUsersText = "Tidak ada pengguna aktif";
        [JsonIgnore] public string OnlineUsersText { get => _onlineUsersText; set { _onlineUsersText = value; OnPropertyChanged(); } }

        private double _liveSuhu;
        [JsonIgnore] public double LiveSuhu { get => _liveSuhu; set { _liveSuhu = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveSuhuDisplay)); } }

        private double _liveKelembapan;
        [JsonIgnore] public double LiveKelembapan { get => _liveKelembapan; set { _liveKelembapan = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveHumDisplay)); } }

        private int _liveTotalWatt;
        [JsonIgnore] public int LiveTotalWatt { get => _liveTotalWatt; set { _liveTotalWatt = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveWattDisplay)); } }

        private string _liveLampText = "Padam";
        [JsonIgnore] public string LiveLampText { get => _liveLampText; set { _liveLampText = value; OnPropertyChanged(); } }

        private string _liveAcText = "Mati";
        [JsonIgnore] public string LiveAcText { get => _liveAcText; set { _liveAcText = value; OnPropertyChanged(); } }

        private string _liveFanText = "Mati";
        [JsonIgnore] public string LiveFanText { get => _liveFanText; set { _liveFanText = value; OnPropertyChanged(); } }

        private string _livePumpText = "Mati";
        [JsonIgnore] public string LivePumpText { get => _livePumpText; set { _livePumpText = value; OnPropertyChanged(); } }

        private string _liveLockText = "Terkunci 🔒";
        [JsonIgnore] public string LiveLockText { get => _liveLockText; set { _liveLockText = value; OnPropertyChanged(); } }

        private string _liveCctvText = "Offline";
        [JsonIgnore] public string LiveCctvText { get => _liveCctvText; set { _liveCctvText = value; OnPropertyChanged(); } }

        private string _lastActivityText = "Menunggu aktivitas...";
        [JsonIgnore] public string LastActivityText { get => _lastActivityText; set { _lastActivityText = value; OnPropertyChanged(); } }

        [JsonIgnore] public ObservableCollection<CustomerDeviceSnapshot> LiveDevices { get; } = new();

        [JsonIgnore] public string AppOnlineLabel => IsAppOnline ? "🟢 APP ON" : "⚫ OFFLINE";
        [JsonIgnore] public string AppOnlineColor => IsAppOnline ? "#1CC88A" : "#8A92B2";
        [JsonIgnore] public string EspOnlineLabel => IsEsp32Online ? "🤖 ESP32 ON" : "🔴 ESP32 OFF";
        [JsonIgnore] public string EspOnlineColor => IsEsp32Online ? "#36B9CC" : "#E74A3B";
        [JsonIgnore] public string LiveSuhuDisplay => $"{LiveSuhu:0.#}°C";
        [JsonIgnore] public string LiveHumDisplay => $"{LiveKelembapan:0.#}%";
        [JsonIgnore] public string LiveWattDisplay => $"{LiveTotalWatt} / {HouseCapacityWatt} W";
    }
}