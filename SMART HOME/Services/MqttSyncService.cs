using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MQTTnet;
using MQTTnet.Protocol;
using SMART_HOME.Models;
using SMART_HOME.ViewModels;
using System.Linq;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SMART_HOME.Services
{
    public class MqttSyncService
    {
        private readonly MainViewModel _vm;
        private readonly IMqttClient _client;
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentDictionary<string, string> _lastPublished = new();

        private const string BrokerHost = "broker.emqx.io";
        private const int BrokerPort = 1883;
        public const string TopicPrefix = "dinishome/dini_rahasia_99";

        public bool IsConnected => _client != null && _client.IsConnected;

        public MqttSyncService(MainViewModel vm)
        {
            _vm = vm;
            var factory = new MqttClientFactory();
            _client = factory.CreateMqttClient();

            _client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
            _client.DisconnectedAsync += OnDisconnectedAsync;
        }

        public async Task StartAsync()
        {
            await ConnectAndSubscribeAsync();
            _ = Task.Run(StreamCameraFramesLoopAsync); // Jalankan pengirim video ke Web
        }

        private async Task ConnectAndSubscribeAsync()
        {
            try
            {
                var optionsBuilder = new MqttClientOptionsBuilder()
                    .WithTcpServer(BrokerHost, BrokerPort)
                    .WithClientId($"dinishome_desktop_{Guid.NewGuid():N}"[..24])
                    .WithCleanStart(true)
                    .WithKeepAlivePeriod(TimeSpan.FromSeconds(30));

                await _client.ConnectAsync(optionsBuilder.Build(), _cts.Token);

                var subOptions = new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f.WithTopic($"{TopicPrefix}/cmd/#"))
                    .Build();

                await _client.SubscribeAsync(subOptions, _cts.Token);
                Debug.WriteLine($"[MQTT] Desktop Terhubung ke Broker Cloud!");

                _lastPublished.Clear();
                await PublishAllStatesAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MQTT ERROR] Gagal konek: {ex.Message}");
            }
        }

        private async Task OnDisconnectedAsync(MqttClientDisconnectedEventArgs args)
        {
            if (_cts.IsCancellationRequested) return;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token);
                if (!_client.IsConnected && !_cts.IsCancellationRequested)
                    await ConnectAndSubscribeAsync();
            }
            catch { }
        }

        // MENERIMA PERINTAH DARI WEB / HP
        private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs args)
        {
            if (args?.ApplicationMessage == null) return Task.CompletedTask;
            string topic = args.ApplicationMessage.Topic ?? string.Empty;
            string payload = args.ApplicationMessage.ConvertPayloadToString()?.Trim() ?? string.Empty;

            Application.Current?.Dispatcher.Invoke(async () =>
            {




                if (topic == $"{TopicPrefix}/cmd/request_sync" || topic == $"{TopicPrefix}/cmd/web_status")
                {
                    _lastPublished.Clear();
                    await PublishAllStatesAsync();
                }
                else if (topic == $"{TopicPrefix}/cmd/lamp")
                {
                    bool wantOn = payload.Equals("ON", StringComparison.OrdinalIgnoreCase);
                    if (wantOn != _vm.IsLampOn)
                    {
                        if (_vm.RoomLamps.Count > 0) _vm.ToggleLampCommand.Execute(null);
                        else { _vm.IsLampOn = wantOn; _vm.SaveData(); }
                    }
                }

                else if (topic == $"{TopicPrefix}/cmd/notif_config")
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(payload);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("WaTargetPhone", out var p1)) _vm.WaTargetPhone = p1.GetString() ?? "";
                        if (root.TryGetProperty("WaToken", out var p2)) _vm.WaToken = p2.GetString() ?? "";
                        if (root.TryGetProperty("IsWaEnabled", out var p3)) _vm.IsWaEnabled = p3.GetBoolean();
                        if (root.TryGetProperty("EmailReceiver", out var p4)) _vm.EmailReceiver = p4.GetString() ?? "";
                        if (root.TryGetProperty("EmailSender", out var p5)) _vm.EmailSender = p5.GetString() ?? "";
                    }
                    catch { }
                }

                else if (topic == $"{TopicPrefix}/cmd/all_lamps")
                {
                    _vm.TurnAllLampsCommand.Execute(payload.ToUpperInvariant());
                }

                else if (topic == $"{TopicPrefix}/cmd/cctv_start_all")
                {
                    _vm.StartAllCamerasCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/cctv_stop_all")
                {
                    _vm.StopAllCamerasCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/cctv_toggle" && int.TryParse(payload, out int camId))
                {
                    var cam = _vm.RegisteredCameras.FirstOrDefault(c => c.Id == camId);
                    if (cam != null) _vm.ToggleCameraItemCommand.Execute(cam);
                }

                else if (topic == $"{TopicPrefix}/cmd/pump")
                {
                    bool wantOn = payload.Equals("ON", StringComparison.OrdinalIgnoreCase);
                    if (wantOn != _vm.IsPumpOn) _vm.TogglePumpCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/fan")
                {
                    bool wantOn = payload.Equals("ON", StringComparison.OrdinalIgnoreCase);
                    if (wantOn != _vm.IsFanOn) _vm.ToggleFanCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/ac")
                {
                    bool wantOn = payload.Equals("ON", StringComparison.OrdinalIgnoreCase);
                    if (wantOn != _vm.IsAcOn) _vm.ToggleAcPowerCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/ac_temp" && int.TryParse(payload, out int temp))
                {
                    _vm.AcTemp = Math.Clamp(temp, 16, 30);
                    _vm.SaveData();
                }
                else if (topic == $"{TopicPrefix}/cmd/lock")
                {
                    bool wantLock = payload.Equals("LOCK", StringComparison.OrdinalIgnoreCase);
                    if (wantLock != _vm.IsDoorLocked) _vm.ToggleDoorLockCommand.Execute(null);
                }
                else if (topic == $"{TopicPrefix}/cmd/pln_capacity" && int.TryParse(payload, out int watt))
                {
                    _vm.HouseCapacityWatt = watt;
                }

                else if (topic == $"{TopicPrefix}/cmd/devices_json")
                {
                    try
                    {
                        var list = JsonSerializer.Deserialize<List<DeviceItem>>(
                            payload, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (list != null)
                        {
                            _vm.AllDevices.Clear();
                            _vm.RoomLamps.Clear();
                            foreach (var dev in list)
                            {
                                _vm.AllDevices.Add(dev);
                                if (dev.Category == "Lampu")
                                {
                                    _vm.RoomLamps.Add(new LampItem
                                    {
                                        DeviceId = dev.Id,
                                        RoomName = dev.Room,
                                        LampName = dev.DeviceName,
                                        Watt = dev.Watt,
                                        PinArduino = dev.PinArduino,
                                        IsOn = dev.IsActive
                                    });
                                }
                            }

                            var pump = _vm.AllDevices.FirstOrDefault(d => d.Category == "Pompa Air");
                            if (pump != null) _vm.IsPumpOn = pump.IsActive;
                            var fan = _vm.AllDevices.FirstOrDefault(d => d.Category == "Kipas");
                            if (fan != null) _vm.IsFanOn = fan.IsActive;
                            var ac = _vm.AllDevices.FirstOrDefault(d => d.Category == "AC");
                            if (ac != null) _vm.IsAcOn = ac.IsActive;

                            _vm.RecalculatePowerSafety();
                            _vm.SaveData();
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[MQTT Device Sync Error] {ex.Message}");
                    }
                }

                else if (topic == $"{TopicPrefix}/cmd/schedules_json")
                {
                    try
                    {
                        var list = JsonSerializer.Deserialize<List<ScheduleItem>>(
                            payload, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (list != null)
                        {
                            _vm.DailySchedules.Clear();
                            foreach (var item in list) _vm.DailySchedules.Add(item);
                            _vm.SaveData();
                        }
                    }
                    catch { }
                }
            });

            return Task.CompletedTask;
        }

        // MENGIRIM SELURUH STATUS & DATA ASLI DARI DESKTOP KE WEB
        public async Task PublishAllStatesAsync()
        {
            if (!_client.IsConnected) return;

            await PublishDirectAsync("lamp", _vm.IsLampOn ? "ON" : "OFF");
            await PublishDirectAsync("lamp_badge", _vm.LampNotificationText ?? "Padam");
            await PublishDirectAsync("pump", _vm.IsPumpOn ? "ON" : "OFF");
            await PublishDirectAsync("fan", _vm.IsFanOn ? "ON" : "OFF");
            await PublishDirectAsync("ac", _vm.IsAcOn ? "ON" : "OFF");
            await PublishDirectAsync("ac_temp", _vm.AcTemp.ToString());
            await PublishDirectAsync("lock", _vm.IsDoorLocked ? "LOCK" : "UNLOCK");
            await PublishDirectAsync("suhu", Math.Round(_vm.Suhu).ToString());
            await PublishDirectAsync("kelembapan", _vm.Kelembapan.ToString());
            await PublishDirectAsync("total_watt", _vm.CurrentTotalWatt.ToString());
            await PublishDirectAsync("pln_watt", _vm.HouseCapacityWatt.ToString());
            await PublishDirectAsync("wa_target", _vm.WaTargetPhone ?? "");
            var notifCfg = new
            {
                _vm.WaTargetPhone,
                _vm.WaToken,
                _vm.IsWaEnabled,
                _vm.EmailReceiver,
                _vm.EmailSender
            };
            await PublishDirectAsync("notif_config", JsonSerializer.Serialize(notifCfg));

            // Kirim status CCTV & daftar kamera
            await PublishDirectAsync("cctv_status", _vm.CctvNotificationText ?? "Offline");
            try
            {
                var camList = _vm.RegisteredCameras.Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.SourceType,
                    c.Url,
                    c.WebcamName,
                    c.AutoConnect,
                    c.IsStreaming
                }).ToList();
                await PublishDirectAsync("cameras_json", JsonSerializer.Serialize(camList));
            }
            catch { }

           

            try
            {
                string devJson = JsonSerializer.Serialize(_vm.AllDevices);
                await PublishDirectAsync("devices_json", devJson);

                string schJson = JsonSerializer.Serialize(_vm.DailySchedules);
                await PublishDirectAsync("schedules_json", schJson);
            }
            catch { }
        }

        private async Task StreamCameraFramesLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    if (_client != null && _client.IsConnected && _vm.RegisteredCameras.Any(c => c.IsStreaming))
                    {
                        var activeCams = _vm.RegisteredCameras.Where(c => c.IsStreaming).ToList();
                        foreach (var cam in activeCams)
                        {
                            string? base64Img = null;

                            Application.Current?.Dispatcher?.Invoke(() =>
                            {
                                if (cam.CurrentFrame is BitmapSource frame && frame.PixelWidth > 0)
                                {
                                    double scale = frame.PixelWidth > 360 ? 360.0 / frame.PixelWidth : 1.0;
                                    BitmapSource scaled = scale < 1.0
                                        ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                                        : frame;

                                    var encoder = new JpegBitmapEncoder { QualityLevel = 50 };
                                    encoder.Frames.Add(BitmapFrame.Create(scaled));
                                    using var ms = new MemoryStream();
                                    encoder.Save(ms);
                                    base64Img = "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
                                }
                            });

                            if (!string.IsNullOrEmpty(base64Img))
                            {
                                var msg = new MqttApplicationMessageBuilder()
                                    .WithTopic($"{TopicPrefix}/state/cam_frame/{cam.Id}")
                                    .WithPayload(base64Img)
                                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtMostOnce)
                                    .WithRetainFlag(false)
                                    .Build();

                                await _client.PublishAsync(msg, _cts.Token);
                            }
                        }
                    }
                }
                catch { }
                await Task.Delay(350, _cts.Token); // ~3 FPS lancar untuk preview Web
            }
        }

        private async Task PublishDirectAsync(string subTopic, string value)
        {
            string fullTopic = $"{TopicPrefix}/state/{subTopic}";
            try
            {
                var msg = new MqttApplicationMessageBuilder()
                    .WithTopic(fullTopic)
                    .WithPayload(value)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag(true)
                    .Build();

                await _client.PublishAsync(msg, _cts.Token);
                _lastPublished[fullTopic] = value;
            }
            catch { }
        }
    }
}