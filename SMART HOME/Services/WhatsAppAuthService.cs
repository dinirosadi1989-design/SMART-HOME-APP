using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Json;

namespace SMART_HOME.Services
{
    public class PendingWaSession
    {
        public string SessionId { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public bool IsVerified { get; set; }
    }

    public static class WhatsAppAuthService
    {
        private static readonly ConcurrentDictionary<string, PendingWaSession> _sessionsById = new();
        private static readonly ConcurrentDictionary<string, string> _sessionIdByToken = new();

        private const string FALLBACK_FONNTE_TOKEN = "wtBZywgFq6zV2C5JbNCc";

        public static string NormalizePhone(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string digits = new string(raw.Where(char.IsDigit).ToArray());
            if (digits.StartsWith("0")) digits = "62" + digits[1..];
            else if (digits.StartsWith("8")) digits = "62" + digits;
            return digits;
        }

        private static string GetLocalLanIp()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 65530);
                if (socket.LocalEndPoint is IPEndPoint ep)
                    return ep.Address.ToString();
            }
            catch { }
            return "localhost";
        }

        public static (string HouseTitle, string HouseTagline) GetAdminBranding()
        {
            string title = string.Empty;
            string tagline = string.Empty;

            // 1. Prioritas utama: data deployment aktif di Admin (customer_apps.json)
            foreach (var file in GetCandidateJsonFiles().Where(f =>
                Path.GetFileName(f).Equals("customer_apps.json", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;

                    foreach (var item in doc.RootElement.EnumerateArray().Reverse())
                    {
                        bool isRunning = !TryGetPropIgnoreCase(item, "IsRunning", out var runProp) || runProp.ValueKind != JsonValueKind.False;
                        if (!isRunning) continue;

                        string t = GetStringPropIgnoreCase(item, "CustomAppTitle", "HouseTitle", "CustomerName");
                        string tg = GetStringPropIgnoreCase(item, "CustomTagline", "HouseTagline");
                        if (!string.IsNullOrWhiteSpace(t))
                        {
                            title = t;
                            tagline = string.IsNullOrWhiteSpace(tg) ? "Rumahku Surgaku" : tg;
                            return (title, tagline);
                        }
                    }
                }
                catch { }
            }

            // 2. Prioritas kedua: smarthome_server_state.json
            foreach (var file in GetCandidateJsonFiles().Where(f =>
                Path.GetFileName(f).Equals("smarthome_server_state.json", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    string t = GetStringPropIgnoreCase(doc.RootElement, "HouseTitle", "CustomAppTitle");
                    string tg = GetStringPropIgnoreCase(doc.RootElement, "HouseTagline", "CustomTagline");
                    if (!string.IsNullOrWhiteSpace(t))
                    {
                        title = t;
                        tagline = string.IsNullOrWhiteSpace(tg) ? "Rumahku Surgaku" : tg;
                        return (title, tagline);
                    }
                }
                catch { }
            }

            return ("Dini's Home", "Rumahku Surgaku");
        }

        public static async Task<(string HouseTitle, string HouseTagline)> GetAdminBrandingAsync()
        {
            // Coba ambil dari Server (:5000) terlebih dahulu jika sedang aktif
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                var json = await http.GetFromJsonAsync<JsonElement>("http://localhost:5000/api/branding");
                string t = GetStringPropIgnoreCase(json, "houseTitle");
                string tg = GetStringPropIgnoreCase(json, "houseTagline");
                if (!string.IsNullOrWhiteSpace(t))
                    return (t, string.IsNullOrWhiteSpace(tg) ? "Rumahku Surgaku" : tg);
            }
            catch { }

            return GetAdminBranding();
        }

        private static IEnumerable<string> GetCandidateJsonFiles()
        {
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            dirs.Add(baseDir);
            dirs.Add(Path.Combine(baseDir, "Data"));

            // Cek folder AppData & Documents yang umum dipakai menyimpan JSON
            string[] appFolders = { "SMART_HOME", "SMART HOME", "SmartHome", "DinisHome" };
            Environment.SpecialFolder[] roots =
            {
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.MyDocuments
            };

            foreach (var root in roots)
            {
                string rootPath = Environment.GetFolderPath(root);
                foreach (var name in appFolders)
                    dirs.Add(Path.Combine(rootPath, name));
            }

            // Jika dijalankan dari SMART_HOME.Server saat Debug, ikut cek folder output SMART HOME
            try
            {
                DirectoryInfo? cur = new DirectoryInfo(baseDir);
                for (int i = 0; i < 6 && cur != null; i++)
                {
                    string wpfBin = Path.Combine(cur.FullName, "SMART HOME", "bin");
                    if (Directory.Exists(wpfBin))
                    {
                        foreach (var sub in Directory.GetDirectories(wpfBin, "*", SearchOption.AllDirectories))
                            dirs.Add(sub);
                        break;
                    }
                    cur = cur.Parent;
                }
            }
            catch { }

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                string[] files;
                try { files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly); }
                catch { continue; }

                var foundFiles = new List<string>();
                foreach (var innerDir in dirs)
                {
                    if (!Directory.Exists(innerDir)) continue;
                    try
                    {
                        foreach (var f in Directory.GetFiles(innerDir, "*.json", SearchOption.TopDirectoryOnly))
                        {
                            string fn = Path.GetFileName(f);
                            if (fn.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
                                fn.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase) ||
                                fn.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) ||
                                fn.Equals("global.json", StringComparison.OrdinalIgnoreCase))
                                continue;

                            foundFiles.Add(f);
                        }
                    }
                    catch { }
                }

                foreach (var f in foundFiles.OrderByDescending(File.GetLastWriteTimeUtc))
                    yield return f;
            }
        }

        public static (bool Found, string CustomerName, string FonnteToken, string NormalizedPhone) FindRegisteredCustomer(string inputPhone)
        {
            string target = NormalizePhone(inputPhone);
            if (string.IsNullOrEmpty(target) || target.Length < 9)
                return (false, string.Empty, string.Empty, string.Empty);

            foreach (var file in GetCandidateJsonFiles())
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var res = SearchElementForPhone(doc.RootElement, target);
                    if (res.Found) return res;
                }
                catch { }
            }

            return (false, string.Empty, string.Empty, string.Empty);
        }

        private static (bool Found, string CustomerName, string FonnteToken, string NormalizedPhone) SearchElementForPhone(JsonElement el, string target)
        {
            if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                {
                    var res = SearchElementForPhone(item, target);
                    if (res.Found) return res;
                }
            }
            else if (el.ValueKind == JsonValueKind.Object)
            {
                // 1. Cek properti nomor WA (case-insensitive)
                string rawPhones = GetStringPropIgnoreCase(el,
                    "PhoneNumber", "NoWa", "NoWhatsApp", "WhatsApp", "CustomerPhone",
                    "Phone", "WaNumber", "NoHp", "Telp", "WaTargetPhone");

                bool matched = !string.IsNullOrWhiteSpace(rawPhones) &&
                    rawPhones.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                             .Any(p => NormalizePhone(p) == target);

                // Cek juga jika ada array AllowedPhones
                if (!matched && TryGetPropIgnoreCase(el, "AllowedPhones", out var allowedArr) && allowedArr.ValueKind == JsonValueKind.Array)
                {
                    matched = allowedArr.EnumerateArray()
                        .Select(e => NormalizePhone(e.GetString()))
                        .Any(p => p == target);
                }

                if (matched)
                {
                    if (TryGetPropIgnoreCase(el, "IsActive", out var actProp) && actProp.ValueKind == JsonValueKind.False)
                        return (false, string.Empty, string.Empty, string.Empty);

                    string name = GetStringPropIgnoreCase(el,
                        "CustomerName", "Nama", "Name", "CustomAppTitle", "FullName", "HouseTitle");
                    if (string.IsNullOrWhiteSpace(name)) name = "Pelanggan Smart Home";

                    string token = GetStringPropIgnoreCase(el,
                        "FonnteToken", "WaToken", "TokenFonnte", "ApiKey");
                    if (string.IsNullOrWhiteSpace(token)) token = FALLBACK_FONNTE_TOKEN;

                    return (true, name, token, target);
                }

                // 2. Cek properti anak jika berupa array/object bersarang
                foreach (var prop in el.EnumerateObject())
                {
                    if (prop.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                    {
                        var res = SearchElementForPhone(prop.Value, target);
                        if (res.Found) return res;
                    }
                }
            }

            return (false, string.Empty, string.Empty, string.Empty);
        }

        private static bool TryGetPropIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }

        private static string GetStringPropIgnoreCase(JsonElement obj, params string[] names)
        {
            foreach (var n in names)
            {
                if (TryGetPropIgnoreCase(obj, n, out var prop) && prop.ValueKind == JsonValueKind.String)
                {
                    var val = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
                }
            }
            return string.Empty;
        }

        private static string GenerateSecureToken(int length = 8)
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            Span<byte> bytes = stackalloc byte[length];
            RandomNumberGenerator.Fill(bytes);
            char[] result = new char[length];
            for (int i = 0; i < length; i++)
                result[i] = chars[bytes[i] % chars.Length];
            return new string(result);
        }

        public static async Task<(bool Success, string Message, string SessionId, string CustomerName)> RequestLoginLinkAsync(
            string inputPhone, string serverBaseUrl, string appSource = "Smart Home")
        {
            CleanupExpired();

            var (found, name, fonnteToken, normalizedPhone) = FindRegisteredCustomer(inputPhone);
            if (!found)
                return (false, "Nomor WhatsApp belum terdaftar di Admin atau belum aktif.", string.Empty, string.Empty);

            string cleanBase = serverBaseUrl.TrimEnd('/');
            if (cleanBase.Contains("localhost", StringComparison.OrdinalIgnoreCase) ||
                cleanBase.Contains("127.0.0.1"))
            {
                string lanIp = GetLocalLanIp();
                cleanBase = cleanBase
                    .Replace("localhost", lanIp, StringComparison.OrdinalIgnoreCase)
                    .Replace("127.0.0.1", lanIp);
            }

            string sessionId = Guid.NewGuid().ToString("N");
            string token = GenerateSecureToken(8);
            string verifyUrl = $"{cleanBase}/api/auth/verify?token={token}";

            var session = new PendingWaSession
            {
                SessionId = sessionId,
                Token = token,
                Phone = normalizedPhone,
                CustomerName = name,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
                IsVerified = false
            };

            _sessionsById[sessionId] = session;
            _sessionIdByToken[token] = sessionId;

            string msg =
                $"🔐 *VERIFIKASI LOGIN {appSource.ToUpper()}*\n\n" +
                $"Halo *{name}*,\n" +
                $"Klik link di bawah ini untuk masuk ke aplikasi:\n\n" +
                $"👉 {verifyUrl}\n\n" +
                $"Atau masukkan Kode Token: *{token}*\n" +
                $"⏳ _Berlaku 5 menit. Jangan bagikan link ini._";

            bool sent = await WhatsAppService.SendMessageAsync(fonnteToken, normalizedPhone, msg);
            if (!sent)
            {
                _sessionsById.TryRemove(sessionId, out _);
                _sessionIdByToken.TryRemove(token, out _);
                return (false, "Gagal mengirim pesan WA. Cek Token Fonnte / koneksi internet.", string.Empty, string.Empty);
            }

            return (true, $"Link verifikasi telah dikirim ke WhatsApp ({normalizedPhone}).", sessionId, name);
        }

        public static (bool Valid, string Message, PendingWaSession? Session) VerifyToken(string token)
        {
            CleanupExpired();
            if (string.IsNullOrWhiteSpace(token))
                return (false, "Token tidak boleh kosong.", null);

            string cleanToken = token.Trim().ToUpperInvariant();
            if (!_sessionIdByToken.TryGetValue(cleanToken, out var sessionId) ||
                !_sessionsById.TryGetValue(sessionId, out var session))
            {
                return (false, "Link/Token tidak valid atau sudah dipakai.", null);
            }

            if (DateTime.UtcNow > session.ExpiresAtUtc)
                return (false, "Link/Token sudah kadaluarsa (> 5 menit). Silakan minta ulang.", null);

            session.IsVerified = true;
            _sessionIdByToken.TryRemove(cleanToken, out _);
            return (true, $"Verifikasi berhasil! Selamat datang, {session.CustomerName}.", session);
        }

        public static (bool Exists, bool IsVerified, bool IsExpired, string CustomerName, string Phone) GetSessionStatus(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || !_sessionsById.TryGetValue(sessionId, out var s))
                return (false, false, true, string.Empty, string.Empty);

            bool expired = DateTime.UtcNow > s.ExpiresAtUtc;
            return (true, s.IsVerified, expired, s.CustomerName, s.Phone);
        }

        private static void CleanupExpired()
        {
            var now = DateTime.UtcNow;
            foreach (var kv in _sessionsById)
            {
                if (now > kv.Value.ExpiresAtUtc.AddMinutes(10))
                {
                    _sessionsById.TryRemove(kv.Key, out _);
                    _sessionIdByToken.TryRemove(kv.Value.Token, out _);
                }
            }
        }
    }
}