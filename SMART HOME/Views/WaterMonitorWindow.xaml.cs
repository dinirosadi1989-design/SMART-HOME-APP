using MQTTnet;
using MQTTnet.Protocol;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SMART_HOME.Views
{
    public partial class WaterMonitorWindow : Window
    {
        private const string TOPIC_PREFIX = "dinishome/dini_rahasia_99";
        private const string MQTT_HOST = "broker.emqx.io";
        private const int MQTT_PORT = 1883;

        private readonly object? _mainVm;
        private readonly string _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "water_config.json");
        private IMqttClient? _mqttClient;
        private WaterStateData _state = new();

        public WaterMonitorWindow(object? mainViewModel = null)
        {
            InitializeComponent();
            _mainVm = mainViewModel;

            LoadConfig();
            SyncFromMainViewModel();
            RenderUI();

            Loaded += async (_, _) => await InitMqttAsync();
            Closed += async (_, _) => await DisconnectMqttAsync();
        }

        private class WaterStateData
        {
            public bool IsPumpOn { get; set; }
            public int PumpWatt { get; set; } = 125;
            public int TankCapacity { get; set; } = 1000;
            public int TankLevelPct { get; set; } = 0;
            public bool WellSafe { get; set; } = true;
            public bool AutoTank { get; set; } = true;
            public int MinTankPct { get; set; } = 25;
            public int MaxTankPct { get; set; } = 95;
            public double FlowRate { get; set; } = 0.0;
            public int WaterTodayLiters { get; set; } = 0;
            public bool ValveMain { get; set; } = true;
            public bool ValveGarage { get; set; } = false;
            public int SoilPct { get; set; } = 0;
            public bool ValveGarden { get; set; } = false;
            public bool AutoGarden { get; set; } = true;
            public int MinSoilPct { get; set; } = 35;
            public string GardenSchedule { get; set; } = "06:30, 17:30";
        }

        private void LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    var loaded = JsonSerializer.Deserialize<WaterStateData>(File.ReadAllText(_configPath));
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
            var t = _mainVm.GetType();
            if (t.GetProperty("IsPumpOn")?.GetValue(_mainVm) is bool on)
                _state.IsPumpOn = on;
        }

        private void PushToMainViewModel()
        {
            if (_mainVm == null) return;
            var p = _mainVm.GetType().GetProperty("IsPumpOn");
            if (p != null && p.CanWrite)
                p.SetValue(_mainVm, _state.IsPumpOn);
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

                    if (topic == $"{TOPIC_PREFIX}/state/water_level" && int.TryParse(val, out int wl)) { _state.TankLevelPct = wl; changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/water_flow" && double.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out double fl)) { _state.FlowRate = fl; changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/water_today" && int.TryParse(val, out int wt)) { _state.WaterTodayLiters = wt; changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/soil_moisture" && int.TryParse(val, out int sm)) { _state.SoilPct = sm; changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/well_safe") { _state.WellSafe = (val == "1" || val.Equals("TRUE", StringComparison.OrdinalIgnoreCase)); changed = true; }
                    else if (topic == $"{TOPIC_PREFIX}/state/pump") { _state.IsPumpOn = val == "ON"; changed = true; }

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
                    .WithClientId($"wpf_water_mon_{Guid.NewGuid():N}"[..24])
                    .WithCleanStart(true)
                    .Build();

                await _mqttClient.ConnectAsync(opts);
                await _mqttClient.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f.WithTopic($"{TOPIC_PREFIX}/state/#"))
                    .Build());

                TxtMqttBadge.Text = "● Sensor Cloud Aktif";
                TxtMqttBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF66"));
            }
            catch
            {
                TxtMqttBadge.Text = "● Mode Lokal";
                TxtMqttBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFDE43"));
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

        private void ReadInputsToState()
        {
            if (SelTankCap.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int cap))
                _state.TankCapacity = cap;
            if (int.TryParse(InMinPct.Text, out int minT)) _state.MinTankPct = Math.Clamp(minT, 5, 70);
            if (int.TryParse(InMaxPct.Text, out int maxT)) _state.MaxTankPct = Math.Clamp(maxT, 75, 100);
            if (int.TryParse(InMinSoil.Text, out int minS)) _state.MinSoilPct = Math.Clamp(minS, 10, 80);
            _state.GardenSchedule = InGardenSched.Text.Trim();
            SaveConfig();
        }

        private void RenderUI()
        {
            foreach (ComboBoxItem item in SelTankCap.Items)
            {
                if (item.Tag?.ToString() == _state.TankCapacity.ToString())
                {
                    SelTankCap.SelectedItem = item;
                    break;
                }
            }

            InMinPct.Text = _state.MinTankPct.ToString();
            InMaxPct.Text = _state.MaxTankPct.ToString();

            int pct = Math.Clamp(_state.TankLevelPct, 0, 100);
            int liters = (int)Math.Round((pct / 100.0) * _state.TankCapacity);
            WaterFillBar.Height = 180.0 * (pct / 100.0);
            TxtTankPct.Text = $"{pct}%";
            TxtTankLiters.Text = $"{liters} / {_state.TankCapacity} L";

            if (pct == 0) { TxtTankStatus.Text = "Menunggu Data Sensor"; TxtTankStatus.Foreground = BrushFrom("#FFDE43"); }
            else if (pct <= _state.MinTankPct) { TxtTankStatus.Text = "Air Hampir Habis!"; TxtTankStatus.Foreground = BrushFrom("#FF4D4D"); }
            else if (pct >= _state.MaxTankPct) { TxtTankStatus.Text = "Toren Penuh"; TxtTankStatus.Foreground = BrushFrom("#00FF66"); }
            else { TxtTankStatus.Text = "Level Normal"; TxtTankStatus.Foreground = BrushFrom("#00F0FF"); }

            TxtWellStatus.Text = _state.WellSafe ? "✓ Air Sumur Aman" : "⚠️ Sumur Kering!";
            TxtWellStatus.Foreground = BrushFrom(_state.WellSafe ? "#00FF66" : "#FF4D4D");

            BtnAutoTank.Tag = _state.AutoTank ? "GREEN_ON" : "OFF";
            BtnAutoTank.Content = _state.AutoTank ? "ON" : "OFF";

            PumpHeroBox.BorderBrush = BrushFrom(_state.IsPumpOn ? "#00F0FF" : "#2E5B96");
            TxtPumpSub.Text = $"Status: {(_state.IsPumpOn ? "Menyala" : "Mati")} • Daya: {_state.PumpWatt} W";
            BtnMainPump.Tag = _state.IsPumpOn ? "ON" : "OFF";
            BtnMainPump.Content = _state.IsPumpOn ? "ON" : "OFF";

            TxtFlowRate.Text = _state.FlowRate.ToString("0.0");
            TxtWaterToday.Text = _state.WaterTodayLiters.ToString();

            BtnValveMain.Tag = _state.ValveMain ? "ON" : "OFF";
            BtnValveMain.Content = _state.ValveMain ? "BUKA" : "TUTUP";

            BtnValveGarage.Tag = _state.ValveGarage ? "ON" : "OFF";
            BtnValveGarage.Content = _state.ValveGarage ? "BUKA" : "TUTUP";

            int soil = Math.Clamp(_state.SoilPct, 0, 100);
            TxtSoilPct.Text = $"{soil}%";
            if (SoilBarTrack.ActualWidth > 0)
                SoilBarFill.Width = SoilBarTrack.ActualWidth * (soil / 100.0);

            InMinSoil.Text = _state.MinSoilPct.ToString();
            InGardenSched.Text = _state.GardenSchedule;

            if (soil == 0) { TxtSoilStatusBadge.Text = "Menunggu Sensor"; TxtSoilStatusBadge.Foreground = BrushFrom("#FFDE43"); }
            else if (soil < _state.MinSoilPct) { TxtSoilStatusBadge.Text = "Tanah Kering!"; TxtSoilStatusBadge.Foreground = BrushFrom("#FF4D4D"); }
            else { TxtSoilStatusBadge.Text = "Kelembapan Baik"; TxtSoilStatusBadge.Foreground = BrushFrom("#00FF66"); }

            BtnValveGarden.Tag = _state.ValveGarden ? "GREEN_ON" : "OFF";
            BtnValveGarden.Content = _state.ValveGarden ? "ON" : "OFF";

            BtnAutoGarden.Tag = _state.AutoGarden ? "GREEN_ON" : "OFF";
            BtnAutoGarden.Content = _state.AutoGarden ? "ON" : "OFF";
        }

        private static SolidColorBrush BrushFrom(string hex) =>
            new((Color)ColorConverter.ConvertFromString(hex));

        private void SoilBarTrack_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            int soil = Math.Clamp(_state.SoilPct, 0, 100);
            SoilBarFill.Width = SoilBarTrack.ActualWidth * (soil / 100.0);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnMainPump_Click(object sender, RoutedEventArgs e)
        {
            _state.IsPumpOn = !_state.IsPumpOn;
            SaveConfig();
            PushToMainViewModel();
            PublishMqtt("pump", _state.IsPumpOn ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnAutoTank_Click(object sender, RoutedEventArgs e)
        {
            _state.AutoTank = !_state.AutoTank;
            SaveConfig();
            PublishMqtt("water_auto", _state.AutoTank ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnValveMain_Click(object sender, RoutedEventArgs e)
        {
            _state.ValveMain = !_state.ValveMain;
            SaveConfig();
            PublishMqtt("valve_main", _state.ValveMain ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnValveGarage_Click(object sender, RoutedEventArgs e)
        {
            _state.ValveGarage = !_state.ValveGarage;
            SaveConfig();
            PublishMqtt("valve_garage", _state.ValveGarage ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnValveGarden_Click(object sender, RoutedEventArgs e)
        {
            _state.ValveGarden = !_state.ValveGarden;
            SaveConfig();
            PublishMqtt("valve_garden", _state.ValveGarden ? "ON" : "OFF");
            RenderUI();
        }

        private void BtnAutoGarden_Click(object sender, RoutedEventArgs e)
        {
            _state.AutoGarden = !_state.AutoGarden;
            SaveConfig();
            PublishMqtt("garden_auto", _state.AutoGarden ? "ON" : "OFF");
            RenderUI();
        }

        private void SelTankCap_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            ReadInputsToState();
            RenderUI();
        }

        private void ConfigInput_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            ReadInputsToState();
            RenderUI();
        }

        private void BtnSaveConfig_Click(object sender, RoutedEventArgs e)
        {
            ReadInputsToState();
            string payload = JsonSerializer.Serialize(new
            {
                pump = _state.IsPumpOn,
                auto_tank = _state.AutoTank,
                min_tank = _state.MinTankPct,
                max_tank = _state.MaxTankPct,
                valve_main = _state.ValveMain,
                valve_garage = _state.ValveGarage,
                valve_garden = _state.ValveGarden,
                auto_garden = _state.AutoGarden,
                min_soil = _state.MinSoilPct,
                schedule = _state.GardenSchedule
            });
            PublishMqtt("water_system_json", payload);
            MessageBox.Show("✓ Pengaturan Toren, Keran & Irigasi Tanaman berhasil disimpan dan dikirim ke ESP32!",
                "Tersimpan", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnEspInfo_Click(object sender, RoutedEventArgs e)
        {
            TxtEspCodeBox.Text =
$@"// 1. DATA SENSOR YANG DIKIRIM ESP32 KE APLIKASI (PUBLISH):
{TOPIC_PREFIX}/state/water_level    -> angka ""0"" sampai ""100"" (%)
{TOPIC_PREFIX}/state/water_flow     -> angka debit air ""12.5"" (L/menit)
{TOPIC_PREFIX}/state/water_today    -> total liter hari ini ""340""
{TOPIC_PREFIX}/state/soil_moisture  -> kelembapan tanah ""0"" sampai ""100"" (%)
{TOPIC_PREFIX}/state/well_safe      -> ""1"" (Aman) atau ""0"" (Sumur Kering)

// 2. PERINTAH YANG DITERIMA ESP32 DARI APLIKASI (SUBSCRIBE):
{TOPIC_PREFIX}/cmd/pump             -> ""ON"" / ""OFF"" (Pompa Sumur)
{TOPIC_PREFIX}/cmd/valve_main       -> ""ON"" / ""OFF"" (Solenoid Keran Utama)
{TOPIC_PREFIX}/cmd/valve_garage     -> ""ON"" / ""OFF"" (Solenoid Keran Garasi)
{TOPIC_PREFIX}/cmd/valve_garden     -> ""ON"" / ""OFF"" (Solenoid Siram Tanaman)
{TOPIC_PREFIX}/cmd/water_system_json -> JSON Lengkap Pengaturan Otomatis";

            EspOverlay.Visibility = Visibility.Visible;
        }

        private void BtnCloseEspInfo_Click(object sender, RoutedEventArgs e) => EspOverlay.Visibility = Visibility.Collapsed;
    }
}