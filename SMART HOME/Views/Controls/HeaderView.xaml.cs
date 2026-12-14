using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MQTTnet;

namespace SMART_HOME.Views.Controls
{
    public partial class HeaderView : UserControl
    {
        private Storyboard? _marqueeStoryboard;
        private IMqttClient? _mqttClient;
        private DateTime _lastControllerHb = DateTime.MinValue;
        private bool _isControllerOnline = false;
        private DispatcherTimer? _hbWatchTimer;

        private const string TopicPrefix = "dinishome/dini_rahasia_99";

        public HeaderView()
        {
            InitializeComponent();
            LoadAppVersionInfo();

            Loaded += async (s, e) =>
            {
                StartMarquee();
                StartControllerWatchdog();
                await InitMqttTrackingAsync();
            };

            Unloaded += async (s, e) =>
            {
                _hbWatchTimer?.Stop();
                if (_mqttClient != null)
                {
                    try { await _mqttClient.DisconnectAsync(); } catch { }
                }
            };

            MarqueeCanvas.SizeChanged += (s, e) => StartMarquee();
            MarqueeTextBlock.SizeChanged += (s, e) => StartMarquee();
        }

        private void LoadAppVersionInfo()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();

                // Prioritaskan InformationalVersion (<Version> di .csproj), lalu fallback ke AssemblyVersion
                var infoAttr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (infoAttr != null && !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
                {
                    string raw = infoAttr.InformationalVersion.Split('+')[0].Trim();
                    TxtAppVersion.Text = raw.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? raw : "v" + raw;
                }
                else
                {
                    var ver = assembly.GetName().Version;
                    TxtAppVersion.Text = ver != null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v1.0.0";
                }

                var buildMeta = assembly
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "BuildTimeUtc");

                DateTime updateTime;
                if (buildMeta != null && DateTime.TryParse(
                    buildMeta.Value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime utcTime))
                {
                    updateTime = utcTime.ToLocalTime();
                }
                else
                {
                    string exePath = Environment.ProcessPath ?? assembly.Location;
                    updateTime = File.Exists(exePath) ? File.GetLastWriteTime(exePath) : DateTime.Now;
                }

                TxtLastUpdated.Text = updateTime.ToString("dd MMM, HH:mm", new CultureInfo("id-ID"));
            }
            catch
            {
                TxtAppVersion.Text = "v1.0.0";
                TxtLastUpdated.Text = "-";
            }
        }

        private void StartControllerWatchdog()
        {
            _hbWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _hbWatchTimer.Tick += (s, e) =>
            {
                if (_isControllerOnline && _lastControllerHb != DateTime.MinValue &&
                    (DateTime.UtcNow - _lastControllerHb).TotalSeconds > 20)
                {
                    _isControllerOnline = false;
                    UpdateControllerUI(false);
                }
            };
            _hbWatchTimer.Start();
        }

        private async Task InitMqttTrackingAsync()
        {
            try
            {
                var factory = new MqttClientFactory();
                _mqttClient = factory.CreateMqttClient();

                _mqttClient.ConnectedAsync += async args =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        CloudDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF66"));
                        TxtCloudStatus.Text = "Cloud";
                        TxtCloudStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#90F5B5"));
                    });

                    await _mqttClient.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                        .WithTopicFilter(f => f.WithTopic($"{TopicPrefix}/state/controller"))
                        .WithTopicFilter(f => f.WithTopic($"{TopicPrefix}/state/controller_hb"))
                        .WithTopicFilter(f => f.WithTopic($"{TopicPrefix}/state/suhu"))
                        .Build());
                };

                _mqttClient.DisconnectedAsync += args =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        CloudDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF5252"));
                        TxtCloudStatus.Text = "Offline";
                        TxtCloudStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF8A80"));
                    });
                    return Task.CompletedTask;
                };

                _mqttClient.ApplicationMessageReceivedAsync += args =>
                {
                    string topic = args.ApplicationMessage.Topic ?? string.Empty;
                    string val = args.ApplicationMessage.ConvertPayloadToString()?.Trim() ?? string.Empty;

                    if (topic == $"{TopicPrefix}/state/controller")
                    {
                        bool on = val.Equals("ONLINE", StringComparison.OrdinalIgnoreCase);
                        _isControllerOnline = on;
                        if (on) _lastControllerHb = DateTime.UtcNow;
                        Dispatcher.Invoke(() => UpdateControllerUI(on));
                    }
                    else if (topic == $"{TopicPrefix}/state/controller_hb" || topic == $"{TopicPrefix}/state/suhu")
                    {
                        _isControllerOnline = true;
                        _lastControllerHb = DateTime.UtcNow;
                        Dispatcher.Invoke(() => UpdateControllerUI(true));
                    }

                    return Task.CompletedTask;
                };

                var opts = new MqttClientOptionsBuilder()
                    .WithTcpServer("broker.emqx.io", 1883)
                    .WithClientId($"wpf_hdr_{Guid.NewGuid():N}"[..16])
                    .WithCleanStart(true)
                    .Build();

                await _mqttClient.ConnectAsync(opts);
            }
            catch { }
        }

        private void UpdateControllerUI(bool isOnline)
        {
            if (isOnline)
            {
                ControllerDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF66"));
                TxtControllerStatus.Text = "ESP32: ON";
                TxtControllerStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF88"));
            }
            else
            {
                ControllerDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF5252"));
                TxtControllerStatus.Text = "ESP32: OFF";
                TxtControllerStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF8A80"));
            }
        }

        private void StartMarquee()
        {
            if (MarqueeCanvas.ActualWidth <= 0 || MarqueeTextBlock.ActualWidth <= 0)
                return;

            _marqueeStoryboard?.Stop();

            double startX = MarqueeCanvas.ActualWidth;
            double endX = -MarqueeTextBlock.ActualWidth;
            double distance = startX - endX;
            double speedPixelsPerSecond = 80.0;
            double durationSeconds = distance / speedPixelsPerSecond;

            var animation = new DoubleAnimation
            {
                From = startX,
                To = endX,
                Duration = TimeSpan.FromSeconds(durationSeconds),
                RepeatBehavior = RepeatBehavior.Forever
            };

            _marqueeStoryboard = new Storyboard();
            Storyboard.SetTarget(animation, MarqueeTextBlock);
            Storyboard.SetTargetProperty(animation, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));
            _marqueeStoryboard.Children.Add(animation);
            _marqueeStoryboard.Begin();
        }

        private void MarqueeBorder_MouseEnter(object sender, MouseEventArgs e) => _marqueeStoryboard?.Pause();
        private void MarqueeBorder_MouseLeave(object sender, MouseEventArgs e) => _marqueeStoryboard?.Resume();
    }
}