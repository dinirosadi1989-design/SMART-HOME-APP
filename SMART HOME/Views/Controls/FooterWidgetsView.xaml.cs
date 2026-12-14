using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using MQTTnet;
using MQTTnet.Protocol;

namespace SMART_HOME.Views.Controls
{
    public partial class FooterWidgetsView : UserControl
    {
        public class ActiveUserItem
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public string Platform { get; set; } = "Web";
            public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;

            public string PlatformBadge => Platform switch
            {
                "Android" => "📱 Android",
                "Desktop" => "🖥️ Desktop",
                _ => "🌐 Web"
            };
        }

        private const string TopicPrefix = "dinishome/dini_rahasia_99";
        private readonly string _desktopId = $"wpf_{Environment.MachineName.ToLowerInvariant()}_{Guid.NewGuid().ToString("N")[..4]}";
        private readonly ConcurrentDictionary<string, ActiveUserItem> _presenceMap = new();
        private readonly ObservableCollection<ActiveUserItem> _uiUsers = new();

        private IMqttClient? _mqttClient;
        private DispatcherTimer? _hbTimer;

        public FooterWidgetsView()
        {
            InitializeComponent();
            PresenceListControl.ItemsSource = _uiUsers;

            Loaded += async (s, e) =>
            {
                StartPresenceTimer();
                await InitPresenceMqttAsync();
            };

            Unloaded += async (s, e) =>
            {
                _hbTimer?.Stop();
                if (_mqttClient != null && _mqttClient.IsConnected)
                {
                    try
                    {
                        var clearMsg = new MqttApplicationMessageBuilder()
                            .WithTopic($"{TopicPrefix}/presence/{_desktopId}")
                            .WithPayload("")
                            .WithRetainFlag(true)
                            .Build();
                        await _mqttClient.PublishAsync(clearMsg);
                        await _mqttClient.DisconnectAsync();
                    }
                    catch { }
                }
            };
        }

        private void StartPresenceTimer()
        {
            _hbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _hbTimer.Tick += async (s, e) =>
            {
                await PublishDesktopPresenceAsync();
                RefreshPresenceListUI();
            };
            _hbTimer.Start();
        }

        private async Task InitPresenceMqttAsync()
        {
            try
            {
                var factory = new MqttClientFactory();
                _mqttClient = factory.CreateMqttClient();

                _mqttClient.ConnectedAsync += async args =>
                {
                    await _mqttClient.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                        .WithTopicFilter(f => f.WithTopic($"{TopicPrefix}/presence/#"))
                        .Build());

                    await PublishDesktopPresenceAsync();
                };

                _mqttClient.ApplicationMessageReceivedAsync += args =>
                {
                    string topic = args.ApplicationMessage.Topic ?? string.Empty;
                    if (!topic.StartsWith($"{TopicPrefix}/presence/")) return Task.CompletedTask;

                    string senderId = topic.Substring($"{TopicPrefix}/presence/".Length);
                    string val = args.ApplicationMessage.ConvertPayloadToString()?.Trim() ?? string.Empty;

                    if (string.IsNullOrEmpty(val))
                    {
                        _presenceMap.TryRemove(senderId, out _);
                    }
                    else
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(val);
                            var root = doc.RootElement;
                            string name = root.TryGetProperty("name", out var n) ? (n.GetString() ?? "Keluarga") : "Keluarga";
                            string plat = root.TryGetProperty("platform", out var p) ? (p.GetString() ?? "Web") : "Web";

                            _presenceMap[senderId] = new ActiveUserItem
                            {
                                Id = senderId,
                                Name = senderId == _desktopId ? $"{name} (Anda)" : name,
                                Platform = plat,
                                LastSeenUtc = DateTime.UtcNow
                            };
                        }
                        catch { }
                    }

                    Dispatcher.Invoke(RefreshPresenceListUI);
                    return Task.CompletedTask;
                };

                var opts = new MqttClientOptionsBuilder()
                    .WithTcpServer("broker.emqx.io", 1883)
                    .WithClientId($"wpf_ftr_{Guid.NewGuid():N}"[..16])
                    .WithWillTopic($"{TopicPrefix}/presence/{_desktopId}")
                    .WithWillPayload("")
                    .WithWillRetain(true)
                    .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithCleanStart(true)
                    .Build();

                await _mqttClient.ConnectAsync(opts);
            }
            catch { }
        }

        private async Task PublishDesktopPresenceAsync()
        {
            if (_mqttClient == null || !_mqttClient.IsConnected) return;
            try
            {
                // Baca nama pengguna yang diketik saat Login Desktop (jika ada)
                string savedProfilePath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SMART_HOME", "desktop_user.txt");

                string displayName = File.Exists(savedProfilePath)
                    ? File.ReadAllText(savedProfilePath).Trim()
                    : Environment.MachineName;

                if (string.IsNullOrWhiteSpace(displayName))
                    displayName = Environment.MachineName;

                var payload = JsonSerializer.Serialize(new
                {
                    id = _desktopId,
                    name = displayName,
                    platform = "Desktop",
                    ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });

                var msg = new MqttApplicationMessageBuilder()
                    .WithTopic($"{TopicPrefix}/presence/{_desktopId}")
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag(true)
                    .Build();

                await _mqttClient.PublishAsync(msg);
            }
            catch { }
        }

        private void RefreshPresenceListUI()
        {
            var now = DateTime.UtcNow;
            foreach (var key in _presenceMap.Keys.ToList())
            {
                if (_presenceMap.TryGetValue(key, out var item) && (now - item.LastSeenUtc).TotalSeconds > 45)
                {
                    _presenceMap.TryRemove(key, out _);
                }
            }

            _uiUsers.Clear();
            foreach (var u in _presenceMap.Values.OrderBy(x => x.Platform))
            {
                _uiUsers.Add(u);
            }
            TxtOnlineCount.Text = $"{_uiUsers.Count} Online";
        }
    }
}