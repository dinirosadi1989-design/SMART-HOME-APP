using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MQTTnet;
using MQTTnet.Protocol;
using SMART_HOME.Models;
using SMART_HOME.Services;
using SMART_HOME.Views;

namespace SMART_HOME.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        private DateTime _lastBrandingWriteUtc = DateTime.MinValue;
        private readonly ArduinoSerialService _arduino;
        private readonly StorageService _storage;
        private readonly DispatcherTimer _clockTimer;
        private readonly MqttSyncService _mqtt;

        // Klien MQTT khusus pengirim perintah (/cmd/) langsung ke ESP32
        private IMqttClient? _espCmdClient;
        private readonly SemaphoreSlim _mqttCmdLock = new(1, 1);
        private const string MqttTopicPrefix = "dinishome/dini_rahasia_99";

        private bool _isLoading = true;
        private string _lastAlertSentTime = string.Empty;

        // ================= PENGATURAN PORT ARDUINO =================
        public ObservableCollection<string> AvailablePorts { get; } = [];
        private string _selectedPort = string.Empty;
        private string _arduinoStatusText = "Port Belum Dipilih";

        private string _houseTitle = "Smart Home";
        public string HouseTitle
        {
            get => _houseTitle;
            set { _houseTitle = value; OnPropertyChanged(); }
        }

        private string _houseTagline = string.Empty;
        public string HouseTagline
        {
            get => _houseTagline;
            set { _houseTagline = value; OnPropertyChanged(); }
        }

        public string SelectedPort
        {
            get => _selectedPort;
            set { _selectedPort = value; OnPropertyChanged(); }
        }

        public string ArduinoStatusText
        {
            get => _arduinoStatusText;
            set { _arduinoStatusText = value; OnPropertyChanged(); }
        }

        // ================= WHATSAPP & EMAIL SETTINGS =================
        private string _waToken = string.Empty;
        private string _waTargetPhone = string.Empty;
        private bool _isWaEnabled = false;
        private string _emailReceiver = string.Empty;
        private string _emailSender = string.Empty;

        public string WaToken { get => _waToken; set { _waToken = value; OnPropertyChanged(); SaveData(); } }
        public string WaTargetPhone { get => _waTargetPhone; set { _waTargetPhone = value; OnPropertyChanged(); SaveData(); } }
        public bool IsWaEnabled { get => _isWaEnabled; set { _isWaEnabled = value; OnPropertyChanged(); SaveData(); } }
        public string EmailReceiver { get => _emailReceiver; set { _emailReceiver = value; OnPropertyChanged(); SaveData(); } }
        public string EmailSender { get => _emailSender; set { _emailSender = value; OnPropertyChanged(); SaveData(); } }

        // ================= NAVIGASI & INPUT AGENDA =================
        private int _selectedSettingsTab = 1;
        public int SelectedSettingsTab { get => _selectedSettingsTab; set { _selectedSettingsTab = value; OnPropertyChanged(); } }

        private string _inputScheduleTime = string.Empty;
        private string _inputScheduleTitle = string.Empty;
        private string _inputScheduleCategory = string.Empty;

        public string InputScheduleTime { get => _inputScheduleTime; set { _inputScheduleTime = value; OnPropertyChanged(); } }
        public string InputScheduleTitle { get => _inputScheduleTitle; set { _inputScheduleTitle = value; OnPropertyChanged(); } }
        public string InputScheduleCategory { get => _inputScheduleCategory; set { _inputScheduleCategory = value; OnPropertyChanged(); } }

        // ================= MANAJEMEN DAFTAR CCTV & AUTO-CONNECT =================
        public ObservableCollection<CameraItem> RegisteredCameras { get; } = [];
        public ObservableCollection<string> AvailableWebcams { get; } = [];
        public ObservableCollection<string> CameraModes { get; } =
        [
            "Webcam Laptop / USB",
            "Kamera HP / IP Camera (URL)"
        ];

        private string _inputCamName = string.Empty;
        private string _inputCamMode = "Webcam Laptop / USB";
        private string _inputCamUrl = string.Empty;
        private string _inputCamWebcam = string.Empty;
        private bool _inputCamAutoConnect = false;

        public string InputCamName { get => _inputCamName; set { _inputCamName = value; OnPropertyChanged(); } }
        public string InputCamMode { get => _inputCamMode; set { _inputCamMode = value; OnPropertyChanged(); } }
        public string InputCamUrl { get => _inputCamUrl; set { _inputCamUrl = value; OnPropertyChanged(); } }
        public string InputCamWebcam { get => _inputCamWebcam; set { _inputCamWebcam = value; OnPropertyChanged(); } }
        public bool InputCamAutoConnect { get => _inputCamAutoConnect; set { _inputCamAutoConnect = value; OnPropertyChanged(); } }

        public bool IsCamStreaming => RegisteredCameras.Any(c => c.IsStreaming);
        public string CctvNotificationText
        {
            get
            {
                int active = RegisteredCameras.Count(c => c.IsStreaming);
                return active > 0 ? $"Live ({active})" : "Offline";
            }
        }

        // ================= HEADER & SENSOR =================
        private string _currentTime = DateTime.Now.ToString("HH:mm");
        private string _currentDayName = DateTime.Now.ToString("dddd,", new CultureInfo("id-ID"));
        private string _currentDate = DateTime.Now.ToString("d MMMM yyyy", new CultureInfo("id-ID"));
        private bool _isOnline = NetworkInterface.GetIsNetworkAvailable();
        private double _suhu = 0;
        private int _kelembapan = 0;
        private double _pemakaianHariIni = 0.0;

        public string CurrentTime { get => _currentTime; set { _currentTime = value; OnPropertyChanged(); } }
        public string CurrentDayName { get => _currentDayName; set { _currentDayName = value; OnPropertyChanged(); } }
        public string CurrentDate { get => _currentDate; set { _currentDate = value; OnPropertyChanged(); } }
        public bool IsOnline { get => _isOnline; set { _isOnline = value; OnPropertyChanged(); } }
        public double Suhu { get => _suhu; set { _suhu = value; OnPropertyChanged(); } }
        public int Kelembapan { get => _kelembapan; set { _kelembapan = value; OnPropertyChanged(); } }
        public double PemakaianHariIni { get => _pemakaianHariIni; set { _pemakaianHariIni = value; OnPropertyChanged(); } }

        // ================= STATUS PERANGKAT DASHBOARD =================
        private bool _isLampOn = false;
        private bool _isDoorLocked = true;
        private bool _isPumpOn = false;
        private bool _isFanOn = false;
        private bool _isAcOn = false;
        private int _acTemp = 24;

        public bool IsLampOn { get => _isLampOn; set { _isLampOn = value; OnPropertyChanged(); } }
        public bool IsDoorLocked { get => _isDoorLocked; set { _isDoorLocked = value; OnPropertyChanged(); } }
        public bool IsPumpOn { get => _isPumpOn; set { _isPumpOn = value; OnPropertyChanged(); } }
        public bool IsFanOn { get => _isFanOn; set { _isFanOn = value; OnPropertyChanged(); } }
        public bool IsAcOn { get => _isAcOn; set { _isAcOn = value; OnPropertyChanged(); } }
        public int AcTemp { get => _acTemp; set { _acTemp = value; OnPropertyChanged(); } }

        public string LampNotificationText => RoomLamps.Any()
                    ? (ActiveLampCount > 0 ? $"{ActiveLampCount} Nyala" : "Padam")
                    : (IsLampOn ? "Nyala" : "Padam");

        public bool HasActiveLamps => RoomLamps.Any() ? ActiveLampCount > 0 : IsLampOn;
        public string DoorLockBadgeText => IsDoorLocked ? "Terkunci" : "Terbuka";
        public string PumpBadgeText => IsPumpOn ? "Aktif" : "Mati";
        public string AcBadgeText => IsAcOn ? $"{AcTemp}°C (Nyala)" : "Mati";
        public string FanBadgeText => IsFanOn ? "Aktif" : "Mati";

        // ================= DAYA LISTRIK & KEAMANAN =================
        private int _houseCapacityWatt = 0;
        private int _currentTotalWatt = 0;
        private bool _isOverloaded = false;

        public int HouseCapacityWatt
        {
            get => _houseCapacityWatt;
            set { _houseCapacityWatt = value; OnPropertyChanged(); RecalculatePowerSafety(); SaveData(); }
        }

        public int CurrentTotalWatt { get => _currentTotalWatt; set { _currentTotalWatt = value; OnPropertyChanged(); } }
        public int RemainingWatt => HouseCapacityWatt > 0 ? Math.Max(0, HouseCapacityWatt - CurrentTotalWatt) : 0;

        public double LoadPercentage
        {
            get => HouseCapacityWatt > 0 ? Math.Min(100.0, Math.Round((double)CurrentTotalWatt / HouseCapacityWatt * 100, 1)) : 0;
            set { }
        }

        public bool IsOverloaded { get => _isOverloaded; set { _isOverloaded = value; OnPropertyChanged(); } }

        // ================= COLLECTIONS =================
        public ObservableCollection<LampItem> RoomLamps { get; } = [];
        public ObservableCollection<DeviceItem> AllDevices { get; } = [];
        public ObservableCollection<ScheduleItem> DailySchedules { get; } = [];
        public ObservableCollection<string> Categories { get; } =
        [
            "Lampu", "AC", "Pompa Air", "Kunci Pintu", "Kipas", "Elektronik Lain"
        ];

        public int TotalLampCount => RoomLamps.Count;
        public int ActiveLampCount => RoomLamps.Count(l => l.IsOn);
        public int TotalLampWatt => RoomLamps.Where(l => l.IsOn).Sum(l => l.Watt);
        public int TotalDeviceCount => AllDevices.Count;
        public int ActiveDeviceCount => AllDevices.Count(d => d.IsActive);

        private string _inputCategory = "Lampu";
        private string _inputName = string.Empty;
        private string _inputBrand = string.Empty;
        private int _inputWatt = 0;
        private string _inputRoom = string.Empty;
        private string _inputPin = string.Empty;

        public string InputCategory { get => _inputCategory; set { _inputCategory = value; OnPropertyChanged(); } }
        public string InputName { get => _inputName; set { _inputName = value; OnPropertyChanged(); } }
        public string InputBrand { get => _inputBrand; set { _inputBrand = value; OnPropertyChanged(); } }
        public int InputWatt { get => _inputWatt; set { _inputWatt = value; OnPropertyChanged(); } }
        public string InputRoom { get => _inputRoom; set { _inputRoom = value; OnPropertyChanged(); } }
        public string InputPin { get => _inputPin; set { _inputPin = value; OnPropertyChanged(); } }

        // ================= COMMANDS =================
        public ICommand ToggleLampCommand { get; }
        public ICommand TogglePumpCommand { get; }
        public ICommand ToggleDoorLockCommand { get; }
        public ICommand ToggleFanCommand { get; }
        public ICommand ToggleAcPowerCommand { get; }
        public ICommand IncreaseAcCommand { get; }
        public ICommand DecreaseAcCommand { get; }
        public ICommand SetModeCommand { get; }

        public ICommand OpenLampSettingsCommand { get; }
        public ICommand OpenCctvDetailCommand { get; }
        public ICommand OpenMainSettingsCommand { get; }
        public ICommand OpenDeviceSettingsCommand { get; }
        public ICommand OpenAgendaSettingsCommand { get; }
        public ICommand OpenNotificationSettingsCommand { get; }
        public ICommand OpenArduinoSettingsCommand { get; }
        public ICommand RefreshPortsCommand { get; }
        public ICommand ConnectArduinoPortCommand { get; }

        public ICommand AddNewCameraCommand { get; }
        public ICommand ToggleCameraItemCommand { get; }
        public ICommand DeleteCameraItemCommand { get; }
        public ICommand SaveCameraConfigCommand { get; }
        public ICommand RefreshWebcamsCommand { get; }

        public ICommand ToggleLampItemCommand { get; }
        public ICommand ToggleDeviceItemCommand { get; }
        public ICommand TurnAllLampsCommand { get; }
        public ICommand SetCapacityPresetCommand { get; }
        public ICommand AddNewDeviceCommand { get; }
        public ICommand DeleteDeviceCommand { get; }

        public ICommand SelectTabCommand { get; }
        public ICommand SendStatusToWaCommand { get; }
        public ICommand TriggerAgendaWaCommand { get; }
        public ICommand AddNewScheduleCommand { get; }
        public ICommand AddScheduleCommand { get; }
        public ICommand DeleteScheduleCommand { get; }

        public ICommand OpenAllCctvCommand { get; }
        public ICommand StartAllCamerasCommand { get; }
        public ICommand StopAllCamerasCommand { get; }

        // ================= KONSTRUKTOR =================
        public MainViewModel()
        {
            _storage = new StorageService();
            var savedData = _storage.Load();

            HouseCapacityWatt = savedData.HouseCapacityWatt;
            AcTemp = savedData.AcTemp > 0 ? savedData.AcTemp : 24;
            IsDoorLocked = savedData.IsDoorLocked;
            WaToken = savedData.WhatsAppToken ?? string.Empty;
            WaTargetPhone = savedData.WhatsAppTargetPhone ?? string.Empty;
            IsWaEnabled = savedData.IsWaNotificationEnabled;
            EmailReceiver = savedData.EmailReceiver ?? string.Empty;
            EmailSender = savedData.EmailSender ?? string.Empty;
            SelectedPort = savedData.SelectedPort ?? string.Empty;

            if (savedData.Devices != null)
            {
                foreach (var dev in savedData.Devices)
                {
                    if (dev.Category == "Lampu") dev.IsActive = false;
                    AllDevices.Add(dev);
                }
            }

            if (savedData.Lamps != null)
            {
                foreach (var lamp in savedData.Lamps)
                {
                    lamp.IsOn = false;
                    RoomLamps.Add(lamp);
                }
            }

            if (savedData.Schedules != null)
            {
                foreach (var sch in savedData.Schedules) DailySchedules.Add(sch);
            }

            if (savedData.Cameras != null)
            {
                foreach (var cam in savedData.Cameras)
                {
                    cam.StreamingStateChanged += OnAnyCameraStateChanged;
                    RegisteredCameras.Add(cam);
                    if (cam.AutoConnect) _ = cam.StartAsync();
                }
            }

            _isLoading = false;

            _arduino = new ArduinoSerialService();
            RefreshArduinoPorts();
            if (!string.IsNullOrWhiteSpace(SelectedPort))
            {
                bool isConn = _arduino.Connect(SelectedPort, 115200);
                ArduinoStatusText = isConn ? $"{SelectedPort} (115200 Baud) - Terhubung" : $"{SelectedPort} - Belum Terhubung";
            }
            else
            {
                ArduinoStatusText = AvailablePorts.Any() ? "Siap Dihubungkan (Pilih Port)" : "Tidak Ada Perangkat Serial Terdeteksi";
            }
            RefreshWebcams();

            OpenMainSettingsCommand = new RelayCommand(() =>
            {
                var win = new MainSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenDeviceSettingsCommand = new RelayCommand(() =>
            {
                var win = new DeviceSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenAgendaSettingsCommand = new RelayCommand(() =>
            {
                var win = new AgendaSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenNotificationSettingsCommand = new RelayCommand(() =>
            {
                var win = new NotificationSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenArduinoSettingsCommand = new RelayCommand(() =>
            {
                RefreshArduinoPorts();
                var win = new ArduinoSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenLampSettingsCommand = new RelayCommand(() =>
            {
                var win = new LampSettingsWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenCctvDetailCommand = new RelayCommand(() =>
            {
                RefreshWebcams();
                var win = new CctvDetailWindow { DataContext = this, Owner = Application.Current.MainWindow };
                win.ShowDialog();
            });

            OpenAllCctvCommand = new RelayCommand(() =>
            {
                var win = new AllCctvWindow { DataContext = this, Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow };
                win.ShowDialog();
            });

            StartAllCamerasCommand = new RelayCommand(async () =>
            {
                foreach (var cam in RegisteredCameras.ToList())
                {
                    if (!cam.IsStreaming && !cam.IsServiceRunning) await cam.StartAsync();
                }
                OnAnyCameraStateChanged();
            });

            StopAllCamerasCommand = new RelayCommand(async () =>
            {
                foreach (var cam in RegisteredCameras.ToList())
                {
                    if (cam.IsStreaming || cam.IsServiceRunning) await cam.StopAsync();
                }
                OnAnyCameraStateChanged();
            });

            RefreshPortsCommand = new RelayCommand(RefreshArduinoPorts);
            RefreshWebcamsCommand = new RelayCommand(RefreshWebcams);
            SaveCameraConfigCommand = new RelayCommand(SaveData);

            ConnectArduinoPortCommand = new RelayCommand(() =>
            {
                if (string.IsNullOrWhiteSpace(SelectedPort)) return;
                _arduino.Disconnect();
                bool ok = _arduino.Connect(SelectedPort, 115200);
                if (ok)
                {
                    ArduinoStatusText = $"{SelectedPort} (115200 Baud) - Terhubung";
                    SaveData();
                    MessageBox.Show($"Berhasil terhubung ke ESP32/Arduino di {SelectedPort}!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    ArduinoStatusText = $"{SelectedPort} - Gagal Terhubung";
                    MessageBox.Show($"Gagal membuka port {SelectedPort}.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });

            AddNewCameraCommand = new RelayCommand(async () =>
            {
                if (string.IsNullOrWhiteSpace(InputCamName))
                {
                    MessageBox.Show("Mohon isi nama kamera/ruangan!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                int newId = RegisteredCameras.Any() ? RegisteredCameras.Max(c => c.Id) + 1 : 1;
                var newCam = new CameraItem
                {
                    Id = newId,
                    Name = InputCamName,
                    SourceType = InputCamMode,
                    Url = InputCamUrl,
                    WebcamName = InputCamWebcam,
                    AutoConnect = InputCamAutoConnect
                };

                newCam.StreamingStateChanged += OnAnyCameraStateChanged;
                RegisteredCameras.Add(newCam);
                InputCamName = string.Empty;
                InputCamUrl = string.Empty;
                SaveData();

                if (newCam.AutoConnect)
                {
                    await AutoConnectCameraAsync(newCam);
                    NotifyStatusChange($"CCTV ({newCam.Name})", "DITAMBAHKAN & LIVE 📹", newCam.SourceType);
                }
            });

            ToggleCameraItemCommand = new RelayCommand<CameraItem>(async cam =>
            {
                if (cam == null) return;
                if (cam.IsStreaming || cam.IsServiceRunning)
                {
                    await cam.StopAsync();
                    NotifyStatusChange($"CCTV ({cam.Name})", "DIMATIKAN (OFF)");
                }
                else
                {
                    bool ok = await cam.StartAsync();
                    if (!ok && cam.SourceType == "Webcam Laptop / USB")
                    {
                        MessageBox.Show($"Gagal menyalakan webcam '{cam.WebcamName}'.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                OnAnyCameraStateChanged();
            });

            DeleteCameraItemCommand = new RelayCommand<CameraItem>(async cam =>
            {
                if (cam == null) return;
                await cam.StopAsync();
                RegisteredCameras.Remove(cam);
                SaveData();
                OnPropertyChanged(nameof(IsCamStreaming));
                OnPropertyChanged(nameof(CctvNotificationText));
            });

            // ==================== 6. PERINTAH KONTROL PERANGKAT (LANGSUNG KIRIM KE ESP32 VIA MQTT + SERIAL) ====================
            ToggleDoorLockCommand = new RelayCommand(() =>
            {
                IsDoorLocked = !IsDoorLocked;
                OnPropertyChanged(nameof(IsDoorLocked));
                OnPropertyChanged(nameof(DoorLockBadgeText));

                var lockDev = AllDevices.FirstOrDefault(d => d.Category == "Kunci Pintu");
                if (lockDev != null) lockDev.IsActive = IsDoorLocked;

                string cmdVal = IsDoorLocked ? "LOCK" : "UNLOCK";
                _arduino.SendCommand(IsDoorLocked ? "LOCK:1" : "LOCK:0");
                _ = SendMqttCommandToEspAsync("lock", cmdVal);

                SaveData();
                NotifyStatusChange("Kunci Pintu Utama", IsDoorLocked ? "TERKUNCI (AMAN) 🔒" : "TERBUKA 🔓");
            });

            TogglePumpCommand = new RelayCommand(() =>
            {
                IsPumpOn = !IsPumpOn;
                OnPropertyChanged(nameof(IsPumpOn));
                OnPropertyChanged(nameof(PumpBadgeText));

                var pumpDev = AllDevices.FirstOrDefault(d => d.Category == "Pompa Air");
                if (pumpDev != null) pumpDev.IsActive = IsPumpOn;

                RecalculatePowerSafety();
                string cmdVal = IsPumpOn ? "ON" : "OFF";
                _arduino.SendCommand($"PUMP:{cmdVal}");
                _ = SendMqttCommandToEspAsync("pump", cmdVal);

                SaveData();
                NotifyStatusChange("Pompa Air", IsPumpOn ? "MENYALA (ON) 🚰" : "MATI (OFF)");
            });

            ToggleAcPowerCommand = new RelayCommand(() =>
            {
                IsAcOn = !IsAcOn;
                OnPropertyChanged(nameof(IsAcOn));
                OnPropertyChanged(nameof(AcBadgeText));

                var acDev = AllDevices.FirstOrDefault(d => d.Category == "AC");
                if (acDev != null) acDev.IsActive = IsAcOn;

                RecalculatePowerSafety();
                string cmdVal = IsAcOn ? "ON" : "OFF";
                _arduino.SendCommand(IsAcOn ? $"AC:ON" : "AC:OFF");
                _ = SendMqttCommandToEspAsync("ac", cmdVal);
                if (IsAcOn) _ = SendMqttCommandToEspAsync("ac_temp", AcTemp.ToString());

                SaveData();
                NotifyStatusChange("AC Ruangan", IsAcOn ? $"MENYALA ({AcTemp}°C) ❄" : "MATI (OFF)");
            });

            IncreaseAcCommand = new RelayCommand(() =>
            {
                if (AcTemp < 30) AcTemp++;
                OnPropertyChanged(nameof(AcTemp));
                OnPropertyChanged(nameof(AcBadgeText));
                if (IsAcOn)
                {
                    _arduino.SendCommand($"AC:TEMP:{AcTemp}");
                    _ = SendMqttCommandToEspAsync("ac_temp", AcTemp.ToString());
                    NotifyStatusChange("Suhu AC Ruangan", $"Dinaikkan ke {AcTemp}°C ❄");
                }
                SaveData();
            });

            DecreaseAcCommand = new RelayCommand(() =>
            {
                if (AcTemp > 16) AcTemp--;
                OnPropertyChanged(nameof(AcTemp));
                OnPropertyChanged(nameof(AcBadgeText));
                if (IsAcOn)
                {
                    _arduino.SendCommand($"AC:TEMP:{AcTemp}");
                    _ = SendMqttCommandToEspAsync("ac_temp", AcTemp.ToString());
                    NotifyStatusChange("Suhu AC Ruangan", $"Diturunkan ke {AcTemp}°C ❄");
                }
                SaveData();
            });

            ToggleFanCommand = new RelayCommand(() =>
            {
                IsFanOn = !IsFanOn;
                OnPropertyChanged(nameof(IsFanOn));
                OnPropertyChanged(nameof(FanBadgeText));

                var fanDev = AllDevices.FirstOrDefault(d => d.Category == "Kipas");
                if (fanDev != null) fanDev.IsActive = IsFanOn;

                RecalculatePowerSafety();
                string cmdVal = IsFanOn ? "ON" : "OFF";
                _arduino.SendCommand($"FAN:{cmdVal}");
                _ = SendMqttCommandToEspAsync("fan", cmdVal);

                SaveData();
                NotifyStatusChange("Kipas Angin", IsFanOn ? "MENYALA (ON) 🌀" : "MATI (OFF)");
            });

            ToggleLampCommand = new RelayCommand(() =>
            {
                bool targetState = !IsLampOn;
                if (RoomLamps.Any())
                {
                    foreach (var l in RoomLamps)
                    {
                        l.IsOn = targetState;
                        var dev = AllDevices.FirstOrDefault(d => d.Id == l.DeviceId);
                        if (dev != null) dev.IsActive = targetState;
                    }
                    RecalculatePowerSafety();
                }
                else
                {
                    // Tetap izinkan kontrol langsung relay lampu utama ESP32 meskipun daftar kamar masih kosong
                    IsLampOn = targetState;
                    OnPropertyChanged(nameof(IsLampOn));
                    OnPropertyChanged(nameof(LampNotificationText));
                }

                string cmdVal = targetState ? "ON" : "OFF";
                _arduino.SendCommand($"LAMP_{cmdVal}");
                _ = SendMqttCommandToEspAsync("lamp", cmdVal);

                SaveData();
                NotifyStatusChange("Semua Lampu Rumah", targetState ? "MENYALA (ON) 💡" : "PADAM (OFF)", $"{ActiveLampCount} Titik Aktif ({TotalLampWatt} W)");
            });

            ToggleLampItemCommand = new RelayCommand<LampItem>(lamp =>
            {
                if (lamp == null) return;
                lamp.IsOn = !lamp.IsOn;

                var dev = AllDevices.FirstOrDefault(d => d.Id == lamp.DeviceId);
                if (dev != null) dev.IsActive = lamp.IsOn;

                RecalculatePowerSafety();
                string cmdVal = IsLampOn ? "ON" : "OFF";
                _arduino.SendCommand($"LAMP_{(lamp.IsOn ? "ON" : "OFF")}");
                _ = SendMqttCommandToEspAsync("lamp", cmdVal);

                // Jika pin GPIO diisi (misal 23), kirim juga kontrol pin dinamis ke ESP32
                if (int.TryParse(lamp.PinArduino, out int gpio) && gpio > 0)
                    _ = SendMqttCommandToEspAsync($"pin/{gpio}", lamp.IsOn ? "ON" : "OFF");

                SaveData();
                NotifyStatusChange($"Lampu {lamp.RoomName}", lamp.IsOn ? "MENYALA (ON) 💡" : "PADAM (OFF)", $"{lamp.LampName} ({lamp.Watt} W)");
            });

            TurnAllLampsCommand = new RelayCommand<string>(state =>
            {
                bool on = state == "ON";
                foreach (var l in RoomLamps)
                {
                    l.IsOn = on;
                    var dev = AllDevices.FirstOrDefault(d => d.Id == l.DeviceId);
                    if (dev != null) dev.IsActive = on;
                }
                RecalculatePowerSafety();
                string cmdVal = on ? "ON" : "OFF";
                _arduino.SendCommand($"LAMP_{cmdVal}");
                _ = SendMqttCommandToEspAsync("lamp", cmdVal);

                SaveData();
                NotifyStatusChange("Seluruh Lampu Ruangan", on ? "DINYALAKAN SEMUA (ON) 💡" : "DIMATIKAN SEMUA (OFF)", $"Total {ActiveLampCount} Titik ({TotalLampWatt} W)");
            });

            ToggleDeviceItemCommand = new RelayCommand<DeviceItem>(dev =>
            {
                if (dev == null) return;
                dev.IsActive = !dev.IsActive;

                var lamp = RoomLamps.FirstOrDefault(l => l.DeviceId == dev.Id);
                if (lamp != null) lamp.IsOn = dev.IsActive;

                if (dev.Category == "Lampu") IsLampOn = RoomLamps.Any(l => l.IsOn);
                if (dev.Category == "Pompa Air") IsPumpOn = dev.IsActive;
                if (dev.Category == "AC") IsAcOn = dev.IsActive;
                if (dev.Category == "Kipas") IsFanOn = dev.IsActive;

                RecalculatePowerSafety();

                string val = dev.IsActive ? "ON" : "OFF";
                if (dev.Category == "Lampu") _ = SendMqttCommandToEspAsync("lamp", IsLampOn ? "ON" : "OFF");
                else if (dev.Category == "Pompa Air") _ = SendMqttCommandToEspAsync("pump", val);
                else if (dev.Category == "AC") _ = SendMqttCommandToEspAsync("ac", val);
                else if (dev.Category == "Kipas") _ = SendMqttCommandToEspAsync("fan", val);
                else if (dev.Category == "Kunci Pintu") _ = SendMqttCommandToEspAsync("lock", dev.IsActive ? "LOCK" : "UNLOCK");

                if (int.TryParse(dev.PinArduino, out int gpio) && gpio > 0)
                    _ = SendMqttCommandToEspAsync($"pin/{gpio}", val);

                SaveData();
                NotifyStatusChange($"{dev.DeviceName} ({dev.Room})", dev.IsActive ? "MENYALA (ON)" : "MATI (OFF)", $"Merk: {dev.Brand} | Daya: {dev.Watt} W");
            });

            // 7. Manajemen Alat, Agenda & Notifikasi WA
            SetCapacityPresetCommand = new RelayCommand<string>(wattStr =>
            {
                if (int.TryParse(wattStr, out int w)) HouseCapacityWatt = w;
            });

            AddNewDeviceCommand = new RelayCommand(() =>
            {
                if (string.IsNullOrWhiteSpace(InputName))
                {
                    MessageBox.Show("Mohon isi nama peralatan!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                int newId = AllDevices.Any() ? AllDevices.Max(x => x.Id) + 1 : 1;
                string icon = InputCategory switch
                {
                    "Lampu" => "💡",
                    "AC" => "❄",
                    "Pompa Air" => "🚰",
                    "Kunci Pintu" => "🔒",
                    "Kipas" => "🌀",
                    _ => "⚡"
                };

                var newDevice = new DeviceItem
                {
                    Id = newId,
                    Category = InputCategory,
                    DeviceName = InputName,
                    Brand = InputBrand.Trim(),
                    Watt = InputWatt,
                    Room = InputRoom.Trim(),
                    PinArduino = InputPin.Trim(),
                    IsActive = false,
                    IconSymbol = icon
                };
                AllDevices.Add(newDevice);

                if (InputCategory == "Lampu")
                {
                    RoomLamps.Add(new LampItem
                    {
                        DeviceId = newId,
                        RoomName = newDevice.Room,
                        LampName = InputName,
                        Watt = InputWatt,
                        PinArduino = newDevice.PinArduino,
                        IsOn = false
                    });
                }

                InputName = string.Empty;
                InputBrand = string.Empty;
                InputRoom = string.Empty;
                InputPin = string.Empty;
                InputWatt = 0;

                RecalculatePowerSafety();
                SaveData();
            });

            DeleteDeviceCommand = new RelayCommand<DeviceItem>(dev =>
            {
                if (dev == null) return;
                var correspondingLamp = RoomLamps.FirstOrDefault(l => l.DeviceId == dev.Id);
                if (correspondingLamp != null) RoomLamps.Remove(correspondingLamp);
                AllDevices.Remove(dev);
                RecalculatePowerSafety();
                SaveData();
            });

            SelectTabCommand = new RelayCommand<string>(tabNumStr =>
            {
                if (int.TryParse(tabNumStr, out int tab)) SelectedSettingsTab = tab;
            });

            AddNewScheduleCommand = new RelayCommand(() =>
            {
                if (string.IsNullOrWhiteSpace(InputScheduleTitle) || string.IsNullOrWhiteSpace(InputScheduleTime))
                {
                    MessageBox.Show("Mohon masukkan jam dan judul kegiatan agenda!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string cleanTime = NormalizeTimeFormat(InputScheduleTime);

                var newSchedule = new ScheduleItem
                {
                    Time = cleanTime,
                    Title = InputScheduleTitle.Trim(),
                    Category = string.IsNullOrWhiteSpace(InputScheduleCategory) ? "Umum" : InputScheduleCategory.Trim(),
                    IsActive = true
                };

                DailySchedules.Add(newSchedule);
                InputScheduleTitle = string.Empty;
                InputScheduleTime = string.Empty;
                InputScheduleCategory = string.Empty;
                SaveData();

                NotifyStatusChange($"Agenda Baru ({cleanTime} WIB)", $"DIJADWALKAN: {newSchedule.Title}", $"Kategori: {newSchedule.Category}");
                MessageBox.Show($"Jadwal '{newSchedule.Title}' jam {cleanTime} WIB berhasil disimpan & dikirim ke WA!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            });

            AddScheduleCommand = new RelayCommand<ScheduleItem>(sch => { if (sch != null) DailySchedules.Add(sch); SaveData(); });
            DeleteScheduleCommand = new RelayCommand<ScheduleItem>(sch => { if (sch != null) DailySchedules.Remove(sch); SaveData(); });
            SetModeCommand = new RelayCommand<string>(SetMode);

            SendStatusToWaCommand = new RelayCommand(async () =>
            {
                if (string.IsNullOrWhiteSpace(WaTargetPhone) || string.IsNullOrWhiteSpace(WaToken))
                {
                    MessageBox.Show("Mohon atur Nomor WA dan Token API di menu Pengaturan Notifikasi terlebih dahulu!", "Info WA", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string report = BuildFullHouseReport($"LAPORAN LENGKAP {HouseTitle.ToUpper()}");
                bool success = await WhatsAppService.SendMessageAsync(WaToken, WaTargetPhone, report);
                if (success)
                    MessageBox.Show("Laporan lengkap seluruh fasilitas rumah berhasil dikirim ke WhatsApp!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    MessageBox.Show("Gagal mengirim WA. Periksa kembali Token API atau koneksi internet Anda.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            });

            TriggerAgendaWaCommand = new RelayCommand<ScheduleItem>(async sch =>
            {
                if (sch == null) return;
                if (string.IsNullOrWhiteSpace(WaTargetPhone) || string.IsNullOrWhiteSpace(WaToken))
                {
                    MessageBox.Show("Atur Nomor WA dan Token Fonnte di menu Notifikasi terlebih dahulu!", "Info WA", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string fullReport = BuildFullHouseReport($"PENGINGAT AGENDA: {sch.Title} ({sch.Time} WIB)");
                bool ok = await WhatsAppService.SendMessageAsync(WaToken, WaTargetPhone, fullReport);
                if (ok)
                    MessageBox.Show($"Pengingat agenda '{sch.Title}' & kondisi fasilitas rumah berhasil dikirim ke WhatsApp!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    MessageBox.Show("Gagal mengirim pesan WA. Cek koneksi atau Token Fonnte.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            });

            var cultureIndo = new CultureInfo("id-ID");
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += async (s, e) =>
            {
                CurrentTime = DateTime.Now.ToString("HH:mm");
                CurrentDayName = DateTime.Now.ToString("dddd,", cultureIndo);
                CurrentDate = DateTime.Now.ToString("d MMMM yyyy", cultureIndo);
                IsOnline = NetworkInterface.GetIsNetworkAvailable();

                string currentMinute = DateTime.Now.ToString("HH:mm");
                if (currentMinute != _lastAlertSentTime)
                {
                    _lastAlertSentTime = currentMinute;

                    var matchingSchedules = DailySchedules
                        .Where(sch => sch.IsActive && NormalizeTimeFormat(sch.Time) == currentMinute)
                        .ToList();

                    foreach (var sch in matchingSchedules)
                    {
                        if (IsWaEnabled && !string.IsNullOrWhiteSpace(WaToken) && !string.IsNullOrWhiteSpace(WaTargetPhone))
                        {
                            string waScheduleMsg = BuildFullHouseReport($"⏰ JADWAL TIBA ({sch.Time} WIB): {sch.Title}");
                            await WhatsAppService.SendMessageAsync(WaToken, WaTargetPhone, waScheduleMsg);
                        }
                    }

                    if (IsOverloaded && IsWaEnabled && !string.IsNullOrWhiteSpace(WaToken) && !string.IsNullOrWhiteSpace(WaTargetPhone))
                    {
                        string alertMsg = BuildFullHouseReport("⚠️ DARURAT: LISTRIK RUMAH OVERLOAD! ⚠️");
                        await WhatsAppService.SendMessageAsync(WaToken, WaTargetPhone, alertMsg);
                    }
                }
            };
            _clockTimer.Start();

            LoadBrandingFromStorage();
            RecalculatePowerSafety();
            _mqtt = new MqttSyncService(this);
            _ = _mqtt.StartAsync();

            _mqtt = new MqttSyncService(this);
            _ = _mqtt.StartAsync();
            _ = EnsureEspCmdClientConnectedAsync();
        }

        private async Task EnsureEspCmdClientConnectedAsync()
        {
            await _mqttCmdLock.WaitAsync();
            try
            {
                if (_espCmdClient == null)
                    _espCmdClient = new MqttClientFactory().CreateMqttClient();

                if (!_espCmdClient.IsConnected)
                {
                    var opts = new MqttClientOptionsBuilder()
                        .WithTcpServer("broker.emqx.io", 1883)
                        .WithClientId($"wpf_cmd_{Guid.NewGuid():N}"[..16])
                        .WithCleanStart(true)
                        .Build();
                    await _espCmdClient.ConnectAsync(opts);
                }
            }
            catch { }
            finally { _mqttCmdLock.Release(); }
        }

        // ==================== PENGIRIM PERINTAH LANGSUNG KE ESP32 VIA CLOUD MQTT ====================
        private async Task SendMqttCommandToEspAsync(string subTopic, string value)
        {
            await _mqttCmdLock.WaitAsync();
            try
            {
                if (_espCmdClient == null)
                {
                    var factory = new MqttClientFactory();
                    _espCmdClient = factory.CreateMqttClient();
                }

                if (!_espCmdClient.IsConnected)
                {
                    var opts = new MqttClientOptionsBuilder()
                        .WithTcpServer("broker.emqx.io", 1883)
                        .WithClientId($"wpf_cmd_{Guid.NewGuid():N}"[..16])
                        .WithCleanStart(true)
                        .Build();
                    await _espCmdClient.ConnectAsync(opts);
                }

                // 1. Kirim ke /cmd/ agar langsung dieksekusi oleh ESP32 + Arduino Mega!
                var cmdMsg = new MqttApplicationMessageBuilder()
                    .WithTopic($"{MqttTopicPrefix}/cmd/{subTopic}")
                    .WithPayload(value)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build();
                await _espCmdClient.PublishAsync(cmdMsg);

                // 2. Kirim ke /state/ (retained) agar Web & HP Android ikut terupdate instan!
                var stateMsg = new MqttApplicationMessageBuilder()
                    .WithTopic($"{MqttTopicPrefix}/state/{subTopic}")
                    .WithPayload(value)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag(true)
                    .Build();
                await _espCmdClient.PublishAsync(stateMsg);
            }
            catch { }
            finally
            {
                _mqttCmdLock.Release();
            }
        }

        private void OnAnyCameraStateChanged()
        {
            OnPropertyChanged(nameof(IsCamStreaming));
            OnPropertyChanged(nameof(CctvNotificationText));
            _ = _mqtt?.PublishAllStatesAsync();
        }

        private static string NormalizeTimeFormat(string rawTime)
        {
            if (string.IsNullOrWhiteSpace(rawTime)) return "00:00";
            string cleaned = rawTime.Trim().Replace('.', ':').Replace(' ', ':').Replace('-', ':');
            if (!cleaned.Contains(':') && cleaned.Length == 4 && int.TryParse(cleaned, out _))
                cleaned = cleaned.Insert(2, ":");
            if (TimeSpan.TryParse(cleaned, out TimeSpan ts))
                return ts.ToString(@"hh\:mm");
            return rawTime.Trim();
        }

        public void LoadBrandingFromStorage()
        {
            try
            {
                string appsDbPath = Path.Combine(AppContext.BaseDirectory, "customer_apps.json");
                if (!File.Exists(appsDbPath)) return;

                DateTime writeUtc = File.GetLastWriteTimeUtc(appsDbPath);
                if (writeUtc == _lastBrandingWriteUtc) return;
                _lastBrandingWriteUtc = writeUtc;

                string json = File.ReadAllText(appsDbPath);
                var list = JsonSerializer.Deserialize<System.Collections.Generic.List<CustomerAppDeployment>>(json);
                var latestApp = list?
                    .Where(a => a.IsRunning)
                    .OrderByDescending(a => a.LastUpdateDate)
                    .FirstOrDefault();

                if (latestApp != null)
                {
                    if (!string.IsNullOrWhiteSpace(latestApp.CustomAppTitle)) HouseTitle = latestApp.CustomAppTitle;
                    if (!string.IsNullOrWhiteSpace(latestApp.CustomTagline)) HouseTagline = latestApp.CustomTagline;
                }
            }
            catch { }
        }

        private async Task AutoConnectCameraAsync(CameraItem cam)
        {
            await cam.StartAsync();
            OnPropertyChanged(nameof(IsCamStreaming));
            OnPropertyChanged(nameof(CctvNotificationText));
        }

        private string BuildFullHouseReport(string triggerTitle)
        {
            string waktu = DateTime.Now.ToString("dddd, dd MMMM yyyy HH:mm:ss", new CultureInfo("id-ID"));

            string lampDetails = RoomLamps.Any()
                ? string.Join("\n", RoomLamps.Select(l => $"   • {l.RoomName}: {(l.IsOn ? "ON 💡" : "OFF")} ({l.Watt} W)"))
                : "   _(Belum ada titik lampu terdaftar)_";

            string camDetails = RegisteredCameras.Any()
                ? string.Join("\n", RegisteredCameras.Select(c => $"   • {c.Name}: {(c.IsStreaming ? "LIVE 🟢" : "OFF ⚫")}"))
                : "   _(Belum ada kamera terdaftar)_";

            string agendaListText = DailySchedules.Any(s => s.IsActive)
                ? string.Join("\n", DailySchedules.Where(s => s.IsActive).Select(s => $"   • {s.Time} WIB - {s.Title} ({s.Category})"))
                : "   _(Belum ada agenda aktif)_";

            return $"🔔 *{triggerTitle}*\n" +
                   $"🕒 Waktu: *{waktu} WIB*\n" +
                   $"==================================\n" +
                   $"🏠 *STATUS SELURUH FASILITAS RUMAH:*\n" +
                   $"🌡 Suhu: *{Suhu:0}°C* | Kelembapan: *{Kelembapan}%*\n" +
                   $"💡 Lampu Utama: *{LampNotificationText}* ({TotalLampWatt} W)\n" +
                   $"{lampDetails}\n" +
                   $"📹 CCTV: *{CctvNotificationText}*\n" +
                   $"{camDetails}\n" +
                   $"🔒 Door Lock: *{(IsDoorLocked ? "TERKUNCI 🔒" : "TERBUKA 🔓")}*\n" +
                   $"🚰 Pompa Air: *{(IsPumpOn ? "MENYALA (ON) 💧" : "MATI (OFF)")}*\n" +
                   $"❄ AC Ruangan: *{(IsAcOn ? $"MENYALA ({AcTemp}°C) ❄" : "MATI (OFF)")}*\n" +
                   $"🌀 Kipas Angin: *{(IsFanOn ? "MENYALA (ON) 🌀" : "MATI (OFF)")}*\n" +
                   $"📶 Jaringan: *{(IsOnline ? "ONLINE 🟢" : "OFFLINE")}*\n" +
                   $"==================================\n" +
                   $"⚡ *BEBAN LISTRIK:* {CurrentTotalWatt} W / {HouseCapacityWatt} W ({LoadPercentage}%)\n" +
                   $"🛡 *KEAMANAN:* {(IsOverloaded ? "⚠️ PERINGATAN OVERLOAD!" : "✅ SEMUA AMAN")}\n" +
                   $"==================================\n" +
                   $"📅 *AGENDA HARIAN KELUARGA:*\n" +
                   $"{agendaListText}";
        }

        private void NotifyStatusChange(string deviceName, string newStatus, string extraInfo = "")
        {
            if (!IsWaEnabled || string.IsNullOrWhiteSpace(WaToken) || string.IsNullOrWhiteSpace(WaTargetPhone))
                return;

            string title = $"AKTIVITAS: {deviceName} -> {newStatus}";
            if (!string.IsNullOrWhiteSpace(extraInfo))
                title += $" ({extraInfo})";

            string fullMessage = BuildFullHouseReport(title);
            _ = WhatsAppService.SendMessageAsync(WaToken, WaTargetPhone, fullMessage);
        }

        private void RefreshArduinoPorts()
        {
            AvailablePorts.Clear();
            string[] ports = SerialPort.GetPortNames();
            foreach (var p in ports) AvailablePorts.Add(p);
            if (!AvailablePorts.Contains(SelectedPort) && AvailablePorts.Any())
                SelectedPort = AvailablePorts.First();
        }

        private void RefreshWebcams()
        {
            AvailableWebcams.Clear();
            foreach (var cam in UniversalCameraService.GetAvailableWebcams())
                AvailableWebcams.Add(cam);

            if (string.IsNullOrWhiteSpace(InputCamWebcam) && AvailableWebcams.Any())
                InputCamWebcam = AvailableWebcams.First();
        }

        public void SaveData()
        {
            if (_isLoading) return;

            var data = new SmartHomeData
            {
                HouseCapacityWatt = HouseCapacityWatt,
                AcTemp = AcTemp,
                IsDoorLocked = IsDoorLocked,
                WhatsAppToken = WaToken,
                WhatsAppTargetPhone = WaTargetPhone,
                IsWaNotificationEnabled = IsWaEnabled,
                EmailReceiver = EmailReceiver,
                EmailSender = EmailSender,
                SelectedPort = SelectedPort,
                Devices = [.. AllDevices],
                Lamps = [.. RoomLamps],
                Schedules = [.. DailySchedules],
                Cameras = [.. RegisteredCameras]
            };
            _storage.Save(data);
            _ = _mqtt?.PublishAllStatesAsync();
        }

        public void RecalculatePowerSafety()
        {
            CurrentTotalWatt = AllDevices.Where(d => d.IsActive).Sum(d => d.Watt);
            IsOverloaded = HouseCapacityWatt > 0 && CurrentTotalWatt > HouseCapacityWatt;

            if (RoomLamps.Any())
            {
                IsLampOn = RoomLamps.Any(l => l.IsOn);
            }

            OnPropertyChanged(nameof(TotalLampCount));
            OnPropertyChanged(nameof(ActiveLampCount));
            OnPropertyChanged(nameof(TotalLampWatt));
            OnPropertyChanged(nameof(LampNotificationText));
            OnPropertyChanged(nameof(HasActiveLamps));

            OnPropertyChanged(nameof(DoorLockBadgeText));
            OnPropertyChanged(nameof(PumpBadgeText));
            OnPropertyChanged(nameof(AcBadgeText));
            OnPropertyChanged(nameof(FanBadgeText));

            OnPropertyChanged(nameof(TotalDeviceCount));
            OnPropertyChanged(nameof(ActiveDeviceCount));
            OnPropertyChanged(nameof(RemainingWatt));
            OnPropertyChanged(nameof(LoadPercentage));
        }

        private void SetMode(string? mode)
        {
            if (string.IsNullOrEmpty(mode)) return;
            switch (mode)
            {
                case "Home":
                    foreach (var l in RoomLamps) l.IsOn = true;
                    break;
                case "Leave":
                case "Night":
                    IsDoorLocked = true;
                    foreach (var l in RoomLamps) l.IsOn = false;
                    _ = SendMqttCommandToEspAsync("lock", "LOCK");
                    break;
            }
            RecalculatePowerSafety();
            _ = SendMqttCommandToEspAsync("lamp", IsLampOn ? "ON" : "OFF");
            SaveData();
            NotifyStatusChange($"Mode Cepat ({mode})", "DIAKTIFKAN");
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}