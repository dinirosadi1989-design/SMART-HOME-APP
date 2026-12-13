using MQTTnet;
using MQTTnet.Protocol;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SMART_HOME.Views
{
    public partial class SecurityGateWindow : Window
    {
        private const string TOPIC_PREFIX = "dinishome/dini_rahasia_99";
        private const string MQTT_HOST = "broker.emqx.io";
        private const int MQTT_PORT = 1883;

        private readonly object? _mainVm;
        private readonly string _configPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "security_config.json");
        private IMqttClient? _mqttClient;
        private SecurityData _state = new();

        public SecurityGateWindow(object? mainViewModel = null)
        {
            InitializeComponent();
            _mainVm = mainViewModel;

            LoadConfig();
            SyncFromMainViewModel();
            RenderUI();

            Loaded += async (_, _) => await InitMqttAsync();
            Closed += async (_, _) => await DisconnectMqttAsync();
        }

        private class LogEntry
        {
            public string Time { get; set; } = "";
            public string Text { get; set; } = "";
        }

        private class SecurityData
        {
            public bool IsDoorLocked { get; set; } = true;
            public bool DoorPhysClosed { get; set; } = true;
            public bool BackDoorLocked { get; set; } = true;
            public bool AutoLock { get; set; } = true;
            public string GateStatus { get; set; } = "CLOSE";
            public bool GarageOpen { get; set; } = false;
            public bool RfidEnabled { get; set; } = true;
            public string SecurityMode { get; set; } = "HOME";
            public bool PirDetected { get; set; } = false;
            public bool WindowAlert { get; set; } = false;
            public bool SirenOn { get; set; } = false;
            public string LastAccess { get; set; } = "Sistem Siaga";
            public List<LogEntry> Logs { get; set; } = new();
        }

        private void LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    var loaded = JsonSerializer.Deserialize<SecurityData>(File.ReadAllText(_configPath));
                    if (loaded != null) _state = loaded;
                }
            }
            catch { }
        }

        private void SaveConfig()
        {
            try
            {
                File.WriteAllText(_configPath, JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        private void SyncFromMainViewModel()
        {
            if (_mainVm == null) return;
            if (_mainVm.GetType().GetProperty("IsDoorLocked")?.GetValue(_mainVm) is bool locked)
                _state.IsDoorLocked = locked;
        }

        private void PushToMainViewModel()
        {
            if (_mainVm == null) return;
            var p = _mainVm.GetType().GetProperty("IsDoorLocked");
            if (p != null && p.CanWrite)
                p.SetValue(_mainVm, _state.IsDoorLocked);
        }

        private void AddLog(string actionText)
        {
            string now = DateTime.Now.ToString("HH:mm:ss");
            _state.Logs.Insert(0, new LogEntry { Time = now, Text = actionText });
            if (_state.Logs.Count > 25) _state.Logs.RemoveAt(_state.Logs.Count - 1);
            _state.LastAccess = $"{actionText} ({now})";
        }

        private async Task InitMqttAsync()
        {
            try
            {
                var factory = new MqttClientFactory();
                _mqttClient = factory.CreateMqttClient();

                _mqttClient.ApplicationMessageReceivedAsync += args =>
                {
                    string topic = args.ApplicationMessage.Topic ?? "";
                    string val = args.ApplicationMessage.ConvertPayloadToString()?.Trim() ?? "";
                    bool changed = false;

                    if (topic == $"{TOPIC_PREFIX}/state/lock") { _state.IsDoorLocked = (val == "LOCK"); changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/door_sensor") { _state.DoorPhysClosed = (val == "CLOSED"); changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/gate_status" && !string.IsNullOrEmpty(val)) { _state.GateStatus = val; changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/pir_motion")
                    {
                        _state.PirDetected = (val == "1");
                        if (_state.PirDetected) AddLog("⚠️ PIR Mendeteksi Gerakan!");
                        changed = true;
                    }
                    else if (topic == $"{TOPIC_PREFIX}/state/window_sensor")
                    {
                        _state.WindowAlert = (val == "1");
                        if (_state.WindowAlert) AddLog("⚠️ Sensor Jendela Terpicu!");
                        changed = true;
                    }
                    else if (topic == $"{TOPIC_PREFIX}/state/rfid_access" && !string.IsNullOrWhiteSpace(val))
                    {
                        AddLog($"💳 Akses RFID: {val}");
                        changed = true;
                    }

                    if (changed)
                    {
                        SaveConfig();
                        Dispatcher.Invoke(() =>
                        {
                            PushToMainViewModel();
                            RenderUI();
                        });
                    }
                    return Task.CompletedTask;
                };

                var opts = new MqttClientOptionsBuilder()
                    .WithTcpServer(MQTT_HOST, MQTT_PORT)
                    .WithClientId($"wpf_sec_gate_{Guid.NewGuid():N}"[..24])
                    .WithCleanStart(true)
                    .Build();

                await _mqttClient.ConnectAsync(opts);
                await _mqttClient.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f.WithTopic($"{TOPIC_PREFIX}/state/#"))
                    .Build());

                TxtMqttBadge.Text = "● Cloud Siap";
            }
            catch
            {
                TxtMqttBadge.Text = "● Mode Lokal";
                TxtMqttBadge.Foreground = BrushFrom("#FFDE43");
            }
        }

        private async Task DisconnectMqttAsync()
        {
            if (_mqttClient != null)
            {
                try { await _mqttClient.DisconnectAsync(); _mqttClient.Dispose(); } catch { }
                _mqttClient = null;
            }
        }

        private async void PublishMqtt(string subTopic, string payload)
        {
            if (_mqttClient == null || !_mqttClient.IsConnected) return;
            try
            {
                var msg = new MqttApplicationMessageBuilder()
                    .WithTopic($"{TOPIC_PREFIX}/cmd/{subTopic}")
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build();
                await _mqttClient.PublishAsync(msg);
            }
            catch { }
        }

        private void RenderUI()
        {
            bool locked = _state.IsDoorLocked;
            LockRing.BorderBrush = BrushFrom(locked ? "#00FF66" : "#FF4D4D");
            LockRing.Background = BrushFrom(locked ? "#2000FF66" : "#29FF4D4D");
            LockSvg.Fill = BrushFrom(locked ? "#00FF66" : "#FF4D4D");

            TxtMainLockTitle.Text = locked ? "PINTU TERKUNCI AMAN" : "PINTU TERBUKA";
            TxtMainLockTitle.Foreground = BrushFrom(locked ? "#00FF66" : "#FF4D4D");
            TxtLastAccess.Text = $"Terakhir: {_state.LastAccess}";

            BtnMainLock.Tag = locked ? "LOCKED" : "UNLOCKED";
            BtnMainLock.Content = locked ? "🔓 BUKA KUNCI PINTU" : "🔒 KUNCI PINTU SEKARANG";

            TxtDoorSensorBadge.Text = _state.DoorPhysClosed ? "Daun Pintu Tertutup" : "⚠️ Pintu Menganga!";
            TxtDoorSensorBadge.Foreground = BrushFrom(_state.DoorPhysClosed ? "#00FF66" : "#FFDE43");

            BtnBackDoor.Tag = _state.BackDoorLocked ? "GREEN_ON" : "OFF";
            BtnBackDoor.Content = _state.BackDoorLocked ? "KUNCI" : "BUKA";

            BtnAutoLock.Tag = _state.AutoLock ? "ON" : "OFF";
            BtnAutoLock.Content = _state.AutoLock ? "ON" : "OFF";

            // Gate Visual Width
            UpdateGateVisualWidth();
            string gateTxt = _state.GateStatus == "OPEN" ? "TERBUKA" : (_state.GateStatus == "STOP" ? "TERTAHAN / SEPARUH" : "TERTUTUP");
            TxtGateStatusVal.Text = gateTxt;
            TxtGateStatusVal.Foreground = BrushFrom(_state.GateStatus == "CLOSE" ? "#00FF66" : "#FFDE43");
            TxtGateBadge.Text = gateTxt;

            BtnGateOpen.Tag = _state.GateStatus == "OPEN" ? "OPEN" : "";
            BtnGateStop.Tag = _state.GateStatus == "STOP" ? "STOP" : "";
            BtnGateClose.Tag = _state.GateStatus == "CLOSE" ? "CLOSE" : "";

            BtnGarage.Tag = _state.GarageOpen ? "ON" : "OFF";
            BtnGarage.Content = _state.GarageOpen ? "BUKA" : "TUTUP";
            TxtGarageSub.Text = $"Status: {(_state.GarageOpen ? "Terbuka" : "Tertutup")}";

            BtnRfid.Tag = _state.RfidEnabled ? "GREEN_ON" : "OFF";
            BtnRfid.Content = _state.RfidEnabled ? "AKTIF" : "MATI";

            ModeHome.Tag = _state.SecurityMode == "HOME" ? "ACTIVE" : "";
            ModeAway.Tag = _state.SecurityMode == "AWAY" ? "ACTIVE" : "";
            ModeNight.Tag = _state.SecurityMode == "NIGHT" ? "ACTIVE" : "";

            TxtPirStatus.Text = _state.PirDetected ? "⚠️ Gerakan Terdeteksi!" : "Tidak Ada Gerakan";
            TxtPirStatus.Foreground = BrushFrom(_state.PirDetected ? "#FF4D4D" : "#00FF66");

            TxtWindowStatus.Text = _state.WindowAlert ? "⚠️ Terbuka / Getaran!" : "Tertutup Aman";
            TxtWindowStatus.Foreground = BrushFrom(_state.WindowAlert ? "#FF4D4D" : "#00FF66");

            BtnSiren.Tag = _state.SirenOn ? "RINGING" : "";
            BtnSiren.Content = _state.SirenOn ? "🔕 MATIKAN SIRENE ALARM" : "🚨 NYALAKAN SIRENE DARURAT";

            TxtAlarmBadge.Text = _state.SirenOn ? "ALARM BUNYI!" : "Aman";
            TxtAlarmBadge.Foreground = BrushFrom(_state.SirenOn ? "#FF4D4D" : "#00FF66");

            // Log Panel
            SecurityLogPanel.Children.Clear();
            if (_state.Logs.Count == 0)
            {
                SecurityLogPanel.Children.Add(new TextBlock
                {
                    Text = "Belum ada aktivitas tercatat.",
                    Foreground = BrushFrom("#6B8CB8"),
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 52, 0, 0)
                });
            }
            else
            {
                foreach (var log in _state.Logs)
                {
                    var row = new Border
                    {
                        BorderBrush = BrushFrom("#402D558C"),
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Padding = new Thickness(0, 3, 0, 4)
                    };
                    var g = new Grid();
                    g.Children.Add(new TextBlock
                    {
                        Text = log.Text,
                        Foreground = BrushFrom("#CFE4FF"),
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 0, 60, 0)
                    });
                    g.Children.Add(new TextBlock
                    {
                        Text = log.Time,
                        Foreground = BrushFrom("#00F0FF"),
                        FontSize = 11,
                        FontWeight = FontWeights.ExtraBold,
                        HorizontalAlignment = HorizontalAlignment.Right
                    });
                    row.Child = g;
                    SecurityLogPanel.Children.Add(row);
                }
            }
        }

        private void UpdateGateVisualWidth()
        {
            double trackW = GateVisualTrack.ActualWidth > 12 ? GateVisualTrack.ActualWidth - 10 : 300;
            double factor = _state.GateStatus == "OPEN" ? 0.18 : (_state.GateStatus == "STOP" ? 0.55 : 1.0);
            GateBarsVisual.Width = Math.Max(24, trackW * factor);
        }

        private void GateVisualTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateGateVisualWidth();

        private static SolidColorBrush BrushFrom(string hex) =>
            new((Color)ColorConverter.ConvertFromString(hex));

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnMainLock_Click(object sender, RoutedEventArgs e)
        {
            if (_state.IsDoorLocked &&
                MessageBox.Show("🛡️ Konfirmasi buka kunci pintu utama?", "Keamanan Pintu",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _state.IsDoorLocked = !_state.IsDoorLocked;
            AddLog(_state.IsDoorLocked ? "Pintu Utama Dikunci" : "Pintu Utama Dibuka");
            SaveConfig();
            PushToMainViewModel();
            PublishMqtt("lock", _state.IsDoorLocked ? "LOCK" : "UNLOCK");
            RenderUI();
        }

        private async void BtnTempUnlock_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("⏱️ Buka pintu utama selama 5 detik lalu mengunci otomatis?", "Buka Sesaat",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _state.IsDoorLocked = false;
            AddLog("Buka Sesaat (5 Detik)");
            SaveConfig();
            PushToMainViewModel();
            PublishMqtt("lock", "UNLOCK");
            RenderUI();

            await Task.Delay(5000);

            _state.IsDoorLocked = true;
            AddLog("Auto-Lock Terkunci Kembali");
            SaveConfig();
            PushToMainViewModel();
            PublishMqtt("lock", "LOCK");
            if (IsLoaded) RenderUI();
        }

        private void BtnBackDoor_Click(object sender, RoutedEventArgs e)
        {
            _state.BackDoorLocked = !_state.BackDoorLocked;
            AddLog(_state.BackDoorLocked ? "Pintu Belakang Dikunci" : "Pintu Belakang Dibuka");
            SaveConfig();
            PublishMqtt("back_door", _state.BackDoorLocked ? "LOCK" : "UNLOCK");
            RenderUI();
        }

        private void BtnAutoLock_Click(object sender, RoutedEventArgs e)
        {
            _state.AutoLock = !_state.AutoLock;
            SaveConfig();
            PublishMqtt("auto_lock", _state.AutoLock ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnGateOpen_Click(object sender, RoutedEventArgs e) => ControlGate("OPEN");
        private void BtnGateStop_Click(object sender, RoutedEventArgs e) => ControlGate("STOP");
        private void BtnGateClose_Click(object sender, RoutedEventArgs e) => ControlGate("CLOSE");

        private void ControlGate(string cmd)
        {
            _state.GateStatus = cmd;
            string label = cmd == "OPEN" ? "Membuka Pagar Gate" : (cmd == "STOP" ? "Pagar Gate Dijeda" : "Menutup Pagar Gate");
            AddLog(label);
            SaveConfig();
            PublishMqtt("gate", cmd);
            RenderUI();
        }

        private void BtnGarage_Click(object sender, RoutedEventArgs e)
        {
            _state.GarageOpen = !_state.GarageOpen;
            AddLog(_state.GarageOpen ? "Pintu Garasi Dibuka" : "Pintu Garasi Ditutup");
            SaveConfig();
            PublishMqtt("garage", _state.GarageOpen ? "OPEN" : "CLOSE");
            RenderUI();
        }

        private void BtnRfid_Click(object sender, RoutedEventArgs e)
        {
            _state.RfidEnabled = !_state.RfidEnabled;
            SaveConfig();
            PublishMqtt("rfid_enable", _state.RfidEnabled ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnModeHome_Click(object sender, RoutedEventArgs e) => SetMode("HOME");
        private void BtnModeAway_Click(object sender, RoutedEventArgs e) => SetMode("AWAY");
        private void BtnModeNight_Click(object sender, RoutedEventArgs e) => SetMode("NIGHT");

        private void SetMode(string mode)
        {
            _state.SecurityMode = mode;
            AddLog($"Mode Keamanan: {mode}");
            SaveConfig();
            PublishMqtt("security_mode", mode);
            RenderUI();
        }

        private void BtnSiren_Click(object sender, RoutedEventArgs e)
        {
            _state.SirenOn = !_state.SirenOn;
            AddLog(_state.SirenOn ? "🚨 SIRENE ALARM DINYALAKAN!" : "Sirene Alarm Dimatikan");
            SaveConfig();
            PublishMqtt("alarm_siren", _state.SirenOn ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnClearLogs_Click(object sender, RoutedEventArgs e)
        {
            _state.Logs.Clear();
            SaveConfig();
            RenderUI();
        }

        private void BtnEspInfo_Click(object sender, RoutedEventArgs e)
        {
            TxtEspCodeBox.Text =
$@"// 1. DATA SENSOR YANG DIKIRIM ESP32 KE APLIKASI (PUBLISH):
{TOPIC_PREFIX}/state/door_sensor    -> ""CLOSED"" / ""OPEN"" (Reed Switch Pintu)
{TOPIC_PREFIX}/state/gate_status    -> ""OPEN"" / ""STOP"" / ""CLOSE"" (Limit Switch Gate)
{TOPIC_PREFIX}/state/pir_motion     -> ""1"" (Gerakan Terdeteksi) / ""0"" (Aman)
{TOPIC_PREFIX}/state/window_sensor  -> ""1"" (Jendela Terbuka) / ""0"" (Aman)
{TOPIC_PREFIX}/state/rfid_access    -> Nama Kartu / ID RFID yang baru tap

// 2. PERINTAH YANG DITERIMA ESP32 DARI APLIKASI (SUBSCRIBE):
{TOPIC_PREFIX}/cmd/lock             -> ""LOCK"" / ""UNLOCK"" (Solenoid Pintu Utama)
{TOPIC_PREFIX}/cmd/back_door        -> ""LOCK"" / ""UNLOCK"" (Solenoid Pintu Belakang)
{TOPIC_PREFIX}/cmd/gate             -> ""OPEN"" / ""STOP"" / ""CLOSE"" (Motor Pagar Gate)
{TOPIC_PREFIX}/cmd/garage           -> ""OPEN"" / ""CLOSE"" (Motor Pintu Garasi)
{TOPIC_PREFIX}/cmd/alarm_siren      -> ""ON"" / ""OFF"" (Relay Sirene 12V)
{TOPIC_PREFIX}/cmd/security_mode    -> ""HOME"" / ""AWAY"" / ""NIGHT""";

            EspOverlay.Visibility = Visibility.Visible;
        }

        private void BtnCloseEspInfo_Click(object sender, RoutedEventArgs e) => EspOverlay.Visibility = Visibility.Collapsed;
    }
}