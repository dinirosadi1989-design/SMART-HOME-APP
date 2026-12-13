using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SMART_HOME.ViewModels;
using SMART_HOME.Models;

namespace SMART_HOME.Services
{
    public class SmartHomeWebServer
    {
        private readonly MainViewModel _vm;
        private WebApplication? _app;

        // ==================== KONFIGURASI KEAMANAN ====================
        private const string GoogleClientId = "ISI_CLIENT_ID_GOOGLE_ANDA.apps.googleusercontent.com";

        private static readonly string[] AllowedGoogleEmails =
        [
            "dini@gmail.com",
            "admin@gmail.com"
        ];

        private static readonly string[] ExtraAllowedWaNumbers =
        [
            "6281234567890"
        ];

        private const string SessionCookieName = "SH_SECURE_SESSION";
        private static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan LockoutDuration = TimeSpan.FromSeconds(60);

        private readonly ConcurrentDictionary<string, OtpRecord> _otpStore = new();
        private readonly ConcurrentDictionary<string, AttemptRecord> _attempts = new();
        private readonly ConcurrentDictionary<string, SessionRecord> _sessions = new();

        public SmartHomeWebServer(MainViewModel viewModel)
        {
            _vm = viewModel;
        }

        public async Task StartAsync(int port = 5000)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
                WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
            });

            builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
            _app = builder.Build();

            // Header Keamanan Tambahan
            _app.Use(async (ctx, next) =>
            {
                ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
                ctx.Response.Headers["X-Frame-Options"] = "DENY";
                ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                await next();
            });
            _app.UseDefaultFiles();
            _app.UseStaticFiles();

            _app.MapGet("/", async () =>
            {
                string filePath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
                if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
                {
                    return Results.Content(
                        $"<h2 style='font-family:sans-serif;color:red;'>wwwroot/index.html belum ditemukan atau masih kosong!</h2>" +
                        $"<p>Lokasi yang dicari: <code>{filePath}</code></p>",
                        "text/html; charset=utf-8"
                    );
                }

                string html = await File.ReadAllTextAsync(filePath);
                return Results.Content(html, "text/html; charset=utf-8");
            });

            // ==================== 1. LOGIN AKUN GOOGLE ====================
            _app.MapPost("/api/auth/google", async (HttpContext ctx, GoogleLoginReq req) =>
            {
                string ip = GetClientIp(ctx);
                if (IsLockedOut(ip, out int waitSec))
                    return Results.Json(new { authorized = false, message = $"Terlalu banyak percobaan gagal. Coba lagi dalam {waitSec} detik." }, statusCode: 429);

                try
                {
                    var settings = new GoogleJsonWebSignature.ValidationSettings
                    {
                        Audience = [GoogleClientId]
                    };
                    var payload = await GoogleJsonWebSignature.ValidateAsync(req.IdToken, settings);
                    string email = (payload.Email ?? "").Trim().ToLowerInvariant();

                    if (!payload.EmailVerified || !AllowedGoogleEmails.Contains(email))
                    {
                        RegisterFail(ip);
                        return Results.Json(new { authorized = false, message = $"Email '{email}' tidak terdaftar di Whitelist." }, statusCode: 403);
                    }

                    _attempts.TryRemove(ip, out _);
                    CreateSessionCookie(ctx, $"Google: {email}");
                    return Results.Ok(new { authorized = true, email });
                }
                catch
                {
                    RegisterFail(ip);
                    return Results.Json(new { authorized = false, message = "Token Google tidak valid." }, statusCode: 401);
                }
            });

            // ==================== 2. KIRIM OTP KE WHATSAPP ====================
            _app.MapPost("/api/auth/send-otp", async (HttpContext ctx, WaPhoneReq req) =>
            {
                string ip = GetClientIp(ctx);
                if (IsLockedOut(ip, out int waitSec))
                    return Results.Json(new { ok = false, message = $"Terkunci sementara. Tunggu {waitSec} detik." }, statusCode: 429);

                string phone = NormalizePhone(req.Phone);
                if (string.IsNullOrEmpty(phone) || !IsWaNumberAllowed(phone))
                {
                    RegisterFail(ip);
                    return Results.Json(new { ok = false, message = "Nomor WhatsApp tidak terdaftar di Whitelist." }, statusCode: 403);
                }

                if (string.IsNullOrWhiteSpace(_vm.WaToken))
                {
                    return Results.Json(new { ok = false, message = "Token Fonnte belum diisi." }, statusCode: 400);
                }

                string otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                string hash = Sha256($"{otp}:{phone}");
                _otpStore[phone] = new OtpRecord(hash, DateTime.UtcNow.Add(OtpLifetime));

                string msg = $"🔐 *KODE OTP DINI'S HOME*\n\nKode verifikasi login Web Anda: *{otp}*";
                bool sent = await WhatsAppService.SendMessageAsync(_vm.WaToken, phone, msg);

                return sent ? Results.Ok(new { ok = true }) : Results.Json(new { ok = false, message = "Gagal mengirim OTP." }, statusCode: 500);
            });

            // ==================== 3. VERIFIKASI OTP ====================
            _app.MapPost("/api/auth/verify-otp", (HttpContext ctx, WaVerifyReq req) =>
            {
                string ip = GetClientIp(ctx);
                if (IsLockedOut(ip, out int waitSec))
                    return Results.Json(new { verified = false, message = $"Terkunci. Tunggu {waitSec} detik." }, statusCode: 429);

                string phone = NormalizePhone(req.Phone);
                if (!_otpStore.TryGetValue(phone, out var record) || DateTime.UtcNow > record.ExpiresAt)
                {
                    _otpStore.TryRemove(phone, out _);
                    RegisterFail(ip);
                    return Results.Json(new { verified = false, message = "OTP kedaluwarsa." }, statusCode: 401);
                }

                if (Sha256($"{req.Otp?.Trim()}:{phone}") != record.Hash)
                {
                    RegisterFail(ip);
                    return Results.Json(new { verified = false, message = "OTP salah!" }, statusCode: 401);
                }

                _otpStore.TryRemove(phone, out _);
                _attempts.TryRemove(ip, out _);
                CreateSessionCookie(ctx, $"WA: +{phone}");
                return Results.Ok(new { verified = true });
            });

            // ==================== 4. LOGOUT ====================
            _app.MapPost("/api/auth/logout", (HttpContext ctx) =>
            {
                if (ctx.Request.Cookies.TryGetValue(SessionCookieName, out var token))
                    _sessions.TryRemove(token, out _);

                ctx.Response.Cookies.Delete(SessionCookieName);
                return Results.Ok(new { ok = true });
            });

            // ==================== ENDPOINT AMBIL BRANDING RUMAH TERBARU ====================
            _app.MapGet("/api/branding", () =>
            {
                string appsDbPath = Path.Combine(AppContext.BaseDirectory, "customer_apps.json");
                string title = "Dini's Home";
                string tagline = "Rumahku Surgaku";

                try
                {
                    if (File.Exists(appsDbPath))
                    {
                        string json = File.ReadAllText(appsDbPath);
                        var list = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.List<CustomerAppDeployment>>(json);
                        // Ambil app aktif terakhir yang baru di-publish
                        var latestApp = list?.LastOrDefault(a => a.IsRunning);
                        if (latestApp != null)
                        {
                            title = latestApp.CustomAppTitle;
                            tagline = latestApp.CustomTagline;
                        }
                    }
                }
                catch { }

                return Results.Ok(new { houseTitle = title, houseTagline = tagline });
            });

            _app.MapGet("/api/status", (HttpContext ctx) =>
            {
                // Jika ada session check, biarkan
                // Ambil judul dan tagline dari ViewModel (atau default jika kosong)
                string currentTitle = string.IsNullOrWhiteSpace(_vm.HouseTitle) ? "Dini's Home" : _vm.HouseTitle;
                string currentTagline = string.IsNullOrWhiteSpace(_vm.HouseTagline) ? "Rumahku Surgaku" : _vm.HouseTagline;

                return Results.Ok(new
                {
                    // 1. DATA BRANDING DINAMIS
                    houseTitle = currentTitle,
                    houseTagline = currentTagline,

                    // Data perangkat lainnya tetap seperti biasa:
                    suhu = _vm.Suhu,
                    kelembapan = _vm.Kelembapan,
                    isLampOn = _vm.IsLampOn,
                    isPumpOn = _vm.IsPumpOn,
                    isAcOn = _vm.IsAcOn,
                    acTemp = _vm.AcTemp,
                    isFanOn = _vm.IsFanOn,
                    isDoorLocked = _vm.IsDoorLocked,
                    currentTotalWatt = _vm.CurrentTotalWatt,
                    houseCapacityWatt = _vm.HouseCapacityWatt,
                    isOverloaded = _vm.IsOverloaded,
                    cameras = _vm.RegisteredCameras.Select(c => new { c.Id, c.Name, c.SourceType, c.IsStreaming }),
                    schedules = _vm.DailySchedules.Select(s => new { s.Time, s.Title, s.Category, s.IsActive })
                });
            });

            // ==================== 6. KONTROL PERANGKAT ====================
            _app.MapPost("/api/devices/toggle", (HttpContext ctx, DeviceActionReq req) =>
            {
                if (!ValidateSession(ctx, out _)) return Results.Unauthorized();

                Application.Current.Dispatcher.Invoke(() =>
                {
                    switch (req.Device?.ToLowerInvariant())
                    {
                        case "lamp": _vm.ToggleLampCommand.Execute(null); break;
                        case "pump": _vm.TogglePumpCommand.Execute(null); break;
                        case "ac": _vm.ToggleAcPowerCommand.Execute(null); break;
                        case "ac_up": _vm.IncreaseAcCommand.Execute(null); break;
                        case "ac_down": _vm.DecreaseAcCommand.Execute(null); break;
                        case "fan": _vm.ToggleFanCommand.Execute(null); break;
                        case "lock": _vm.ToggleDoorLockCommand.Execute(null); break;
                    }
                });

                return Results.Ok(new { ok = true });
            });

            // ==================== AUTH LINK TOKEN WHATSAPP ====================
            _app.MapPost("/api/auth/request-wa", async (HttpRequest req, WaLoginReq body) =>
            {
                string baseUrl = !string.IsNullOrWhiteSpace(body.BaseUrl)
                    ? body.BaseUrl
                    : $"{req.Scheme}://{req.Host}";

                var res = await WhatsAppAuthService.RequestLoginLinkAsync(
                    body.Phone, baseUrl, body.AppSource ?? "Smart Home");

                return Results.Ok(new
                {
                    success = res.Success,
                    message = res.Message,
                    sessionId = res.SessionId,
                    customerName = res.CustomerName
                });
            });

            _app.MapGet("/api/auth/verify", (HttpContext ctx, string token) =>
            {
                var res = WhatsAppAuthService.VerifyToken(token);
                string title = res.Valid ? "✅ Verifikasi Berhasil!" : "❌ Link Tidak Valid";
                string color = res.Valid ? "#00FF66" : "#FF5252";
                string sub = res.Valid
                    ? "Aplikasi Smart Home Anda akan otomatis masuk dalam beberapa detik. Anda boleh menutup halaman ini atau buka dashboard web di bawah."
                    : res.Message;

                if (res.Valid && res.Session != null)
                    CreateSessionCookie(ctx, $"WA: +{res.Session.Phone}");

                string html = $@"
<!DOCTYPE html><html lang='id'><head><meta charset='UTF-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>{title}</title>
<style>
body{{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#051330;color:#fff;font-family:'Segoe UI',sans-serif;padding:20px;}}
.card{{max-width:420px;width:100%;background:#0C1D38;border:2px solid {color};border-radius:24px;padding:30px;text-align:center;box-shadow:0 0 35px rgba(0,229,255,0.25);}}
a{{display:inline-block;margin-top:18px;padding:12px 24px;border-radius:12px;background:#0077FF;color:#fff;text-decoration:none;font-weight:bold;}}
</style></head>
<body><div class='card'><h2 style='color:{color};'>{title}</h2><p style='color:#BFE8FF;line-height:1.5;'>{sub}</p>
{(res.Valid && res.Session != null ? $"<a href='/?waSession={res.Session.SessionId}'>Buka Dashboard Web</a>" : "")}
</div></body></html>";

                return Results.Content(html, "text/html; charset=utf-8");
            });

            _app.MapGet("/api/auth/status", (HttpContext ctx, string sessionId) =>
            {
                var st = WhatsAppAuthService.GetSessionStatus(sessionId);
                if (st.IsVerified && !st.IsExpired)
                    CreateSessionCookie(ctx, $"WA: +{st.Phone}");

                return Results.Ok(new
                {
                    exists = st.Exists,
                    verified = st.IsVerified,
                    expired = st.IsExpired,
                    customerName = st.CustomerName,
                    phone = st.Phone
                });
            });

            _app.MapPost("/api/auth/verify-code", (HttpContext ctx, WaVerifyCodeReq body) =>
            {
                var res = WhatsAppAuthService.VerifyToken(body.Token);
                if (res.Valid && res.Session != null)
                    CreateSessionCookie(ctx, $"WA: +{res.Session.Phone}");

                return Results.Ok(new
                {
                    success = res.Valid,
                    message = res.Message,
                    customerName = res.Session?.CustomerName ?? "",
                    phone = res.Session?.Phone ?? ""
                });
            });

            // ==================== 7. AGENDA & LAPORAN WA ====================
            _app.MapPost("/api/agenda/add", (HttpContext ctx, AgendaAddReq req) =>
            {
                if (!ValidateSession(ctx, out _)) return Results.Unauthorized();
                Application.Current.Dispatcher.Invoke(() =>
                {
                    _vm.DailySchedules.Add(new ScheduleItem { Time = req.Time, Title = req.Title, Category = req.Category, IsActive = true });
                    _vm.SaveData();
                });
                return Results.Ok(new { ok = true });
            });

            // ==================== 8. ENDPOINT CEK UPDATE APLIKASI (PELANGGAN) ====================
            _app.MapGet("/api/update/check", (HttpContext ctx) =>
            {
                var adminService = new AdminManagementService();
                var (version, url, notes) = adminService.GetLatestVersionInfo();
                return Results.Ok(new { hasUpdate = true, latestVersion = version, downloadUrl = url, releaseNotes = notes });
            });

            await _app.StartAsync();
            Debug.WriteLine($"[WEB SERVER] Berjalan di http://localhost:{port}");
        }

        public record AgendaAddReq(string Time, string Title, string Category);
        public record AgendaDeleteReq(string Time, string Title);
        public record CctvToggleReq(int Id);
        public record GoogleLoginReq(string IdToken);
        public record WaPhoneReq(string Phone);
        public record WaLoginReq(string Phone, string? BaseUrl, string? AppSource);
        public record WaVerifyCodeReq(string Token);
        public record WaVerifyReq(string Phone, string Otp);
        public record DeviceActionReq(string Device);
        public record AppUpdateCheckReq(string CurrentVersion);

        public async Task StopAsync()
        {
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
        }

        private bool IsWaNumberAllowed(string normalizedPhone)
        {
            var desktopNumbers = (_vm.WaTargetPhone ?? "")
                .Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizePhone);

            return ExtraAllowedWaNumbers.Select(NormalizePhone).Contains(normalizedPhone)
                || desktopNumbers.Contains(normalizedPhone);
        }

        private void CreateSessionCookie(HttpContext ctx, string identity)
        {
            string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            _sessions[token] = new SessionRecord(identity, DateTime.UtcNow.Add(SessionLifetime));

            ctx.Response.Cookies.Append(SessionCookieName, token, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = ctx.Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.Add(SessionLifetime)
            });
        }

        private bool ValidateSession(HttpContext ctx, out SessionRecord? session)
        {
            session = null;
            if (!ctx.Request.Cookies.TryGetValue(SessionCookieName, out var token)) return false;
            if (!_sessions.TryGetValue(token, out var s) || DateTime.UtcNow > s.ExpiresAt)
            {
                _sessions.TryRemove(token, out _);
                return false;
            }
            _sessions[token] = s with { ExpiresAt = DateTime.UtcNow.Add(SessionLifetime) };
            session = s;
            return true;
        }

        private bool IsLockedOut(string ip, out int waitSeconds)
        {
            waitSeconds = 0;
            if (_attempts.TryGetValue(ip, out var rec) && rec.LockUntil > DateTime.UtcNow)
            {
                waitSeconds = (int)Math.Ceiling((rec.LockUntil - DateTime.UtcNow).TotalSeconds);
                return true;
            }
            return false;
        }

        private void RegisterFail(string ip)
        {
            var rec = _attempts.GetOrAdd(ip, _ => new AttemptRecord(0, DateTime.MinValue));
            int count = rec.FailCount + 1;
            _attempts[ip] = count >= 3
                ? new AttemptRecord(0, DateTime.UtcNow.Add(LockoutDuration))
                : new AttemptRecord(count, DateTime.MinValue);
        }

        private static string GetClientIp(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        private static string NormalizePhone(string? raw)
        {
            string digits = new((raw ?? "").Where(char.IsDigit).ToArray());
            if (digits.StartsWith("0")) digits = "62" + digits[1..];
            return digits;
        }

        private static string Sha256(string text)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
            return Convert.ToHexString(bytes);
        }

        private record OtpRecord(string Hash, DateTime ExpiresAt);
        private record AttemptRecord(int FailCount, DateTime LockUntil);
        private record SessionRecord(string Identity, DateTime ExpiresAt);
    }
}