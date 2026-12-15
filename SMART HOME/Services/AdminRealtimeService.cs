using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SMART_HOME.Services
{
    public class AdminSecretsConfig
    {
        public string MasterFonnteToken { get; set; } = "";
        public string AdminWaNumber { get; set; } = "";
        public string SmtpEmail { get; set; } = "";
        public string SmtpAppPassword { get; set; } = "";
        public string MasterApiSecret { get; set; } = "SH-ADMIN-" + Guid.NewGuid().ToString("N")[..12].ToUpper();
        public bool ForwardCustomerActivityToAdminWa { get; set; } = false;
    }

    public class AdminRealtimeService : IDisposable
    {
        private static readonly JsonSerializerOptions s_jsonOptions = new() { WriteIndented = true };
        private static readonly char[] s_phoneSeparators = [',', ';', '\n', '\r'];
        private static readonly byte[] s_pingPacket = [0xC0, 0x00];

        private readonly string _secretsPath = Path.Combine(AppContext.BaseDirectory, "admin_secrets.json");
        private CancellationTokenSource? _cts;
        private TcpClient? _tcp;
        private NetworkStream? _stream;
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly HttpClient _http = new();

        public event Action<bool>? ConnectionStateChanged;
        public event Action<string, string>? MessageReceived;

        public bool IsConnected { get; private set; }

        public AdminSecretsConfig LoadSecrets()
        {
            try
            {
                if (File.Exists(_secretsPath))
                {
                    var cfg = JsonSerializer.Deserialize<AdminSecretsConfig>(File.ReadAllText(_secretsPath));
                    if (cfg != null) return cfg;
                }
            }
            catch { }
            var def = new AdminSecretsConfig();
            SaveSecrets(def);
            return def;
        }

        public void SaveSecrets(AdminSecretsConfig cfg)
        {
            string json = JsonSerializer.Serialize(cfg, s_jsonOptions);
            File.WriteAllText(_secretsPath, json);
        }

        public async Task<(bool ok, string detail)> SendWhatsAppAsync(string token, string rawPhones, string message)
        {
            if (string.IsNullOrWhiteSpace(token))
                return (false, "Token Fonnte Admin belum diisi di menu Pengaturan Rahasia Admin!");
            if (string.IsNullOrWhiteSpace(rawPhones))
                return (false, "Nomor WA tujuan kosong!");

            var numbers = rawPhones.Split(s_phoneSeparators, StringSplitOptions.RemoveEmptyEntries);
            int sent = 0;
            string lastErr = "";

            foreach (var raw in numbers)
            {
                var digits = new StringBuilder();
                foreach (char c in raw) if (char.IsDigit(c)) digits.Append(c);
                string num = digits.ToString();
                if (num.Length < 6) continue;
                if (num.StartsWith('0')) num = "62" + num[1..];
                else if (!num.StartsWith("62")) num = "62" + num;

                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.fonnte.com/send");
                    req.Headers.TryAddWithoutValidation("Authorization", token.Trim());
                    req.Content = new FormUrlEncodedContent(
                    [
                        new KeyValuePair<string, string>("target", num),
                        new KeyValuePair<string, string>("message", message),
                        new KeyValuePair<string, string>("countryCode", "62")
                    ]);

                    var res = await _http.SendAsync(req);
                    string body = await res.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.True)
                        sent++;
                    else if (doc.RootElement.TryGetProperty("reason", out var rs))
                        lastErr = rs.GetString() ?? body;
                }
                catch (Exception ex) { lastErr = ex.Message; }
            }

            return sent > 0
                ? (true, $"Terkirim ke {sent} nomor WhatsApp.")
                : (false, string.IsNullOrWhiteSpace(lastErr) ? "Gagal mengirim WA." : lastErr);
        }

        public void StartMqttMonitoring(IEnumerable<string> topicPrefixes)
        {
            StopMqtt();
            _cts = new CancellationTokenSource();
            var list = new List<string>(topicPrefixes);
            _ = Task.Run(() => MqttLoopAsync(list, _cts.Token));
        }

        public void StopMqtt()
        {
            try { _cts?.Cancel(); } catch { }
            try { _tcp?.Close(); } catch { }
            IsConnected = false;
        }

        public async Task SubscribePrefixAsync(string prefix)
        {
            if (!IsConnected || _stream == null || string.IsNullOrWhiteSpace(prefix)) return;
            string clean = prefix.Trim().TrimEnd('/');
            await SendSubscribeAsync([$"{clean}/#"]);
        }

        private async Task MqttLoopAsync(List<string> prefixes, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _tcp = new TcpClient();
                    await _tcp.ConnectAsync("broker.emqx.io", 1883, ct);
                    _stream = _tcp.GetStream();

                    string clientId = "sh_admin_" + Guid.NewGuid().ToString("N")[..8];
                    await SendConnectAsync(clientId, ct);

                    var (pktType, _, payload) = await ReadPacketAsync(_stream, ct);
                    if (pktType != 2 || payload.Length < 2 || payload[1] != 0)
                        throw new Exception("MQTT CONNACK rejected");

                    IsConnected = true;
                    ConnectionStateChanged?.Invoke(true);

                    var filters = new HashSet<string> { "dinishome/#" };
                    foreach (var p in prefixes)
                    {
                        if (!string.IsNullOrWhiteSpace(p))
                            filters.Add(p.Trim().TrimEnd('/') + "/#");
                    }
                    await SendSubscribeAsync(filters);

                    using var pingTimer = new PeriodicTimer(TimeSpan.FromSeconds(20));
                    var pingTask = Task.Run(async () =>
                    {
                        while (await pingTimer.WaitForNextTickAsync(ct))
                        {
                            await _sendLock.WaitAsync(ct);
                            try { await _stream.WriteAsync(s_pingPacket, ct); }
                            finally { _sendLock.Release(); }
                        }
                    }, ct);

                    while (!ct.IsCancellationRequested)
                    {
                        var (type, flags, body) = await ReadPacketAsync(_stream, ct);
                        if (type == 3 && body.Length >= 2)
                        {
                            int topicLen = (body[0] << 8) | body[1];
                            if (2 + topicLen <= body.Length)
                            {
                                string topic = Encoding.UTF8.GetString(body, 2, topicLen);
                                int pos = 2 + topicLen;
                                int qos = (flags >> 1) & 0x03;
                                if (qos > 0 && pos + 2 <= body.Length)
                                {
                                    byte pidHi = body[pos];
                                    byte pidLo = body[pos + 1];
                                    pos += 2;
                                    if (qos == 1)
                                    {
                                        await _sendLock.WaitAsync(ct);
                                        try { await _stream.WriteAsync(new byte[] { 0x40, 0x02, pidHi, pidLo }, ct); }
                                        finally { _sendLock.Release(); }
                                    }
                                }
                                string msg = pos <= body.Length ? Encoding.UTF8.GetString(body, pos, body.Length - pos) : "";
                                MessageReceived?.Invoke(topic, msg);
                            }
                        }
                    }
                }
                catch
                {
                    if (IsConnected)
                    {
                        IsConnected = false;
                        ConnectionStateChanged?.Invoke(false);
                    }
                    try { _tcp?.Close(); } catch { }
                    try { await Task.Delay(4000, ct); } catch { break; }
                }
            }
        }

        private async Task SendConnectAsync(string clientId, CancellationToken ct)
        {
            using var body = new MemoryStream();
            WriteMqttString(body, "MQTT");
            body.WriteByte(4);
            body.WriteByte(0x02);
            body.WriteByte(0x00); body.WriteByte(30);
            WriteMqttString(body, clientId);

            await WritePacketAsync(0x10, body.ToArray(), ct);
        }

        private async Task SendSubscribeAsync(IEnumerable<string> filters)
        {
            if (_stream == null) return;
            using var body = new MemoryStream();
            body.WriteByte(0x00); body.WriteByte(0x01);
            foreach (var f in filters)
            {
                WriteMqttString(body, f);
                body.WriteByte(0x00);
            }
            await WritePacketAsync(0x82, body.ToArray(), CancellationToken.None);
        }

        private async Task WritePacketAsync(byte header, byte[] body, CancellationToken ct)
        {
            if (_stream == null) return;
            using var pkt = new MemoryStream();
            pkt.WriteByte(header);
            int len = body.Length;
            do
            {
                int b = len % 128;
                len /= 128;
                if (len > 0) b |= 128;
                pkt.WriteByte((byte)b);
            } while (len > 0);
            pkt.Write(body, 0, body.Length);

            byte[] raw = pkt.ToArray();
            await _sendLock.WaitAsync(ct);
            try { await _stream.WriteAsync(raw, ct); }
            finally { _sendLock.Release(); }
        }

        private static void WriteMqttString(Stream s, string str)
        {
            byte[] b = Encoding.UTF8.GetBytes(str);
            s.WriteByte((byte)(b.Length >> 8));
            s.WriteByte((byte)(b.Length & 0xFF));
            s.Write(b, 0, b.Length);
        }

        private static async Task<(int type, int flags, byte[] body)> ReadPacketAsync(NetworkStream s, CancellationToken ct)
        {
            byte[] h = await ReadExactAsync(s, 1, ct);
            int type = (h[0] >> 4) & 0x0F;
            int flags = h[0] & 0x0F;

            int multiplier = 1;
            int remaining = 0;
            byte digit;
            do
            {
                byte[] d = await ReadExactAsync(s, 1, ct);
                digit = d[0];
                remaining += (digit & 127) * multiplier;
                multiplier *= 128;
            } while ((digit & 128) != 0);

            byte[] body = remaining > 0 ? await ReadExactAsync(s, remaining, ct) : [];
            return (type, flags, body);
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream s, int count, CancellationToken ct)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n = await s.ReadAsync(buf.AsMemory(offset, count - offset), ct);
                if (n <= 0) throw new IOException("MQTT EOF");
                offset += n;
            }
            return buf;
        }

        public void Dispose()
        {
            StopMqtt();
            GC.SuppressFinalize(this);
        }
    }
}