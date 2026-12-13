using MQTTnet;
using MQTTnet.Protocol;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SMART_HOME.Views
{
    public partial class AcRemoteWindow : Window
    {
        private const string TOPIC_PREFIX = "dinishome/dini_rahasia_99";
        private const string MQTT_HOST = "broker.emqx.io";
        private const int MQTT_PORT = 1883;

        private readonly object? _mainVm;
        private IMqttClient? _mqttClient;

        private readonly string[] _modes = { "COOL", "DRY", "FAN", "AUTO" };
        private readonly string[] _fans = { "AUTO", "LOW", "MED", "HIGH" };

        private bool _isAcOn = false;
        private int _acTemp = 24;
        private double _roomTemp = 27;
        private string _acMode = "COOL";
        private string _acFan = "AUTO";
        private bool _acSwing = true;
        private bool _acTurbo = false;
        private bool _acEco = false;
        private bool _acSleep = false;
        private bool _acQuiet = false;
        private int _acTimer = 0;
        private string _acBrand = "DAIKIN";
        private string _acProtocol = "DAIKIN";

        public AcRemoteWindow(object? mainViewModel = null)
        {
            InitializeComponent();
            _mainVm = mainViewModel;

            LoadFromMainViewModel();
            RenderRemoteUI();

            Loaded += async (_, _) => await InitMqttAsync();
            Closed += async (_, _) => await DisconnectMqttAsync();
        }

        private void LoadFromMainViewModel()
        {
            if (_mainVm == null) return;
            var t = _mainVm.GetType();
            if (t.GetProperty("IsAcOn")?.GetValue(_mainVm) is bool on) _isAcOn = on;
            if (t.GetProperty("AcTemp")?.GetValue(_mainVm) is int temp && temp >= 16 && temp <= 30) _acTemp = temp;
            if (t.GetProperty("Suhu")?.GetValue(_mainVm) is double suhu) _roomTemp = suhu;
        }

        private void PushToMainViewModel()
        {
            if (_mainVm == null) return;
            var t = _mainVm.GetType();
            var pOn = t.GetProperty("IsAcOn");
            if (pOn != null && pOn.CanWrite) pOn.SetValue(_mainVm, _isAcOn);

            var pTemp = t.GetProperty("AcTemp");
            if (pTemp != null && pTemp.CanWrite) pTemp.SetValue(_mainVm, _acTemp);
        }

        private async Task InitMqttAsync()
        {
            try
            {
                var factory = new MqttClientFactory();
                _mqttClient = factory.CreateMqttClient();
                var opts = new MqttClientOptionsBuilder()
                    .WithTcpServer(MQTT_HOST, MQTT_PORT)
                    .WithClientId($"wpf_ac_remote_{Guid.NewGuid():N}"[..24])
                    .WithCleanStart(true)
                    .Build();

                await _mqttClient.ConnectAsync(opts);
                TxtMqttStatus.Text = "● ESP32 Cloud Siap";
                TxtMqttStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF66"));
            }
            catch
            {
                TxtMqttStatus.Text = "● Mode Lokal (Offline)";
                TxtMqttStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFB300"));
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

        private object BuildEsp32Payload() => new
        {
            brand = _acBrand,
            protocol = _acProtocol,
            power = _isAcOn,
            temp = _acTemp,
            mode = _acMode,
            fan = _acFan,
            swing = _acSwing,
            turbo = _acTurbo,
            eco = _acEco,
            sleep = _acSleep,
            quiet = _acQuiet,
            timer_hours = _acTimer
        };

        private async void SyncRemoteCommand(string? cmdTopic = null, string? cmdVal = null)
        {
            PushToMainViewModel();
            RenderRemoteUI();
            _ = BlinkIrAsync();

            if (_mqttClient == null || !_mqttClient.IsConnected) return;

            try
            {
                string json = JsonSerializer.Serialize(BuildEsp32Payload());
                await PublishAsync($"{TOPIC_PREFIX}/cmd/ac_ir_json", json);
                await PublishAsync($"{TOPIC_PREFIX}/cmd/ac", _isAcOn ? "ON" : "OFF");
                await PublishAsync($"{TOPIC_PREFIX}/cmd/ac_temp", _acTemp.ToString());
                if (!string.IsNullOrEmpty(cmdTopic) && cmdVal != null)
                    await PublishAsync($"{TOPIC_PREFIX}/cmd/{cmdTopic}", cmdVal);
            }
            catch { }
        }

        private async Task PublishAsync(string topic, string payload)
        {
            if (_mqttClient == null || !_mqttClient.IsConnected) return;
            var msg = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();
            await _mqttClient.PublishAsync(msg);
        }

        private async Task BlinkIrAsync()
        {
            IrDome.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF2E4C"));
            IrDome.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFD1D8"));
            IrDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF3B30"));
            await Task.Delay(220);
            IrDome.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0A1120"));
            IrDome.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A4B7C"));
            IrDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#335280"));
        }

        private void RenderRemoteUI()
        {
            BtnPower.Tag = _isAcOn ? "ON" : "OFF";
            BtnPowerLabel.Text = _isAcOn ? "MATIKAN AC" : "NYALAKAN AC";

            if (_isAcOn)
            {
                LcdScreen.Background = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString("#0D3559"),
                    (Color)ColorConverter.ConvertFromString("#04152E"), 90);
                LcdScreen.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7000F0FF"));
                LcdChipBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2800FF66"));
                LcdPowerChip.Text = "● AC RUNNING";
                LcdPowerChip.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF66"));
                LcdTempVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E8F9FF"));
                LcdModePill.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F0FF"));
            }
            else
            {
                LcdScreen.Background = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString("#0E1729"),
                    (Color)ColorConverter.ConvertFromString("#09101E"), 90);
                LcdScreen.BorderBrush = Brushes.Transparent;
                LcdChipBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10FFFFFF"));
                LcdPowerChip.Text = "○ STANDBY";
                LcdPowerChip.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5A769E"));
                LcdTempVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4A648C"));
                LcdModePill.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5A769E"));
            }

            LcdBrandLabel.Text = $"{_acBrand} ({_acProtocol})";
            LcdTempVal.Text = _isAcOn ? _acTemp.ToString() : "--";
            LcdRoomTemp.Text = $"Suhu Ruang: {_roomTemp:0.#}°C";

            string modeLabel = _acMode switch
            {
                "COOL" => "COOL (DINGIN)",
                "DRY" => "DRY (KERING)",
                "FAN" => "FAN (ANGIN)",
                _ => "AUTO"
            };
            LcdModePill.Text = _isAcOn ? modeLabel : "STANDBY";
            LcdFanText.Text = _isAcOn ? $"FAN: {_acFan}" : "FAN: -";

            int barCount = !_isAcOn ? 0 : (_acFan == "LOW" ? 1 : _acFan == "MED" ? 2 : _acFan == "HIGH" ? 4 : 3);
            var activeBar = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00F0FF"));
            var offBar = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#20FFFFFF"));
            FanBar1.Background = barCount >= 1 ? activeBar : offBar;
            FanBar2.Background = barCount >= 2 ? activeBar : offBar;
            FanBar3.Background = barCount >= 3 ? activeBar : offBar;
            FanBar4.Background = barCount >= 4 ? activeBar : offBar;

            SetLcdTag(TagSwing, TxtTagSwing, _isAcOn && _acSwing);
            SetLcdTag(TagTurbo, TxtTagTurbo, _isAcOn && _acTurbo);
            SetLcdTag(TagEco, TxtTagEco, _isAcOn && _acEco);
            SetLcdTag(TagSleep, TxtTagSleep, _isAcOn && _acSleep);
            SetLcdTag(TagQuiet, TxtTagQuiet, _isAcOn && _acQuiet);
            TxtTagTimer.Text = _acTimer > 0 ? $"TIMER {_acTimer}H" : "TIMER OFF";
            SetLcdTag(TagTimer, TxtTagTimer, _isAcOn && _acTimer > 0);

            BtnSwing.Tag = (_isAcOn && _acSwing) ? "ON" : "OFF";
            BtnTurbo.Tag = (_isAcOn && _acTurbo) ? "ON" : "OFF";
            BtnEco.Tag = (_isAcOn && _acEco) ? "ON" : "OFF";
            BtnSleep.Tag = (_isAcOn && _acSleep) ? "ON" : "OFF";
            BtnQuiet.Tag = (_isAcOn && _acQuiet) ? "ON" : "OFF";
            BtnTimer.Tag = (_isAcOn && _acTimer > 0) ? "ON" : "OFF";
        }

        private static void SetLcdTag(Border bd, TextBlock txt, bool active)
        {
            bd.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#3300F0FF" : "#0DFFFFFF"));
            bd.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#8000F0FF" : "#00000000"));
            txt.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#70EFFF" : "#50709A"));
        }

        private void Shell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
        private void BtnPower_Click(object sender, RoutedEventArgs e) { _isAcOn = !_isAcOn; SyncRemoteCommand("ac", _isAcOn ? "ON" : "OFF"); }
        private void BtnTempUp_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acTemp = Math.Min(30, _acTemp + 1); _acTurbo = false; SyncRemoteCommand("ac_temp", _acTemp.ToString()); }
        private void BtnTempDown_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acTemp = Math.Max(16, _acTemp - 1); _acTurbo = false; SyncRemoteCommand("ac_temp", _acTemp.ToString()); }

        private void BtnPreset18_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acTemp = 18; _acMode = "COOL"; _acFan = "HIGH"; _acTurbo = true; _acEco = false; SyncRemoteCommand("ac_temp", "18"); }
        private void BtnPreset24_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acTemp = 24; _acMode = "COOL"; _acFan = "AUTO"; _acTurbo = false; _acEco = false; SyncRemoteCommand("ac_temp", "24"); }
        private void BtnPreset26_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acTemp = 26; _acMode = "COOL"; _acFan = "LOW"; _acTurbo = false; _acEco = true; SyncRemoteCommand("ac_temp", "26"); }

        private void BtnMode_Click(object sender, RoutedEventArgs e) { _isAcOn = true; int i = Array.IndexOf(_modes, _acMode); _acMode = _modes[(i + 1) % _modes.Length]; SyncRemoteCommand("ac_mode", _acMode); }
        private void BtnFan_Click(object sender, RoutedEventArgs e) { _isAcOn = true; int i = Array.IndexOf(_fans, _acFan); _acFan = _fans[(i + 1) % _fans.Length]; SyncRemoteCommand("ac_fan", _acFan); }
        private void BtnSwing_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acSwing = !_acSwing; SyncRemoteCommand("ac_swing", _acSwing ? "ON" : "OFF"); }
        private void BtnSleep_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acSleep = !_acSleep; SyncRemoteCommand("ac_sleep", _acSleep ? "ON" : "OFF"); }
        private void BtnQuiet_Click(object sender, RoutedEventArgs e) { _isAcOn = true; _acQuiet = !_acQuiet; SyncRemoteCommand("ac_quiet", _acQuiet ? "ON" : "OFF"); }

        private void BtnTurbo_Click(object sender, RoutedEventArgs e)
        {
            _isAcOn = true; _acTurbo = !_acTurbo;
            if (_acTurbo) { _acEco = false; _acQuiet = false; _acTemp = 16; _acFan = "HIGH"; }
            SyncRemoteCommand("ac_temp", _acTemp.ToString());
        }

        private void BtnEco_Click(object sender, RoutedEventArgs e)
        {
            _isAcOn = true; _acEco = !_acEco;
            if (_acEco) { _acTurbo = false; _acTemp = 26; _acFan = "LOW"; }
            SyncRemoteCommand("ac_temp", _acTemp.ToString());
        }

        private void BtnTimer_Click(object sender, RoutedEventArgs e)
        {
            if (!_isAcOn) return;
            int[] steps = { 0, 1, 2, 4, 8 };
            int i = Array.IndexOf(steps, _acTimer);
            _acTimer = steps[(i + 1) % steps.Length];
            SyncRemoteCommand("ac_timer", _acTimer.ToString());
        }

        private void AcBrandCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            if (AcBrandCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                var parts = tag.Split('|');
                if (parts.Length == 2)
                {
                    _acBrand = parts[0];
                    _acProtocol = parts[1];
                    SyncRemoteCommand("ac_brand", _acProtocol);
                }
            }
        }

        private void BtnEspInfo_Click(object sender, RoutedEventArgs e)
        {
            TxtJsonPreview.Text = JsonSerializer.Serialize(BuildEsp32Payload(), new JsonSerializerOptions { WriteIndented = true });
            EspOverlay.Visibility = Visibility.Visible;
        }

        private void BtnCloseEspOverlay_Click(object sender, RoutedEventArgs e) => EspOverlay.Visibility = Visibility.Collapsed;
    }
}