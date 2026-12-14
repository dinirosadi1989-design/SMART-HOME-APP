using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MQTTnet;
using MQTTnet.Protocol;
using SMART_HOME.Services;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(5000));

// Izinkan akses dari Aplikasi HP / Desktop / Web
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

// ==================== KONFIGURASI PUSAT ====================
string stateFilePath = Path.Combine(AppContext.BaseDirectory, "smarthome_server_state.json");
string desktopApiKey = "RAHASIA_DESKTOP_DINI_2026";
string mqttHost = "broker.emqx.io";
int mqttPort = 1883;
string topicPrefix = "dinishome/dini_rahasia_99";

ServerState houseState = LoadState(stateFilePath);
object stateLock = new();

var otpStore = new ConcurrentDictionary<string, OtpRecord>();
var attempts = new ConcurrentDictionary<string, AttemptRecord>();
var sessions = new ConcurrentDictionary<string, SessionRecord>();
const string SessionCookie = "SH_SECURE_SESSION";

(string Title, string Tagline) GetEffectiveBranding()
{
    var (adminTitle, adminTagline) = WhatsAppAuthService.GetAdminBranding();
    lock (stateLock)
    {
        string title = !string.IsNullOrWhiteSpace(adminTitle) && adminTitle != "Dini's Home"
            ? adminTitle
            : houseState.HouseTitle;
        string tagline = !string.IsNullOrWhiteSpace(adminTagline) && adminTagline != "Rumahku Surgaku"
            ? adminTagline
            : houseState.HouseTagline;
        return (title, tagline);
    }
}

// Fungsi Lokal Pembaca Versi SMART HOME.dll Desktop
static (string Version, string LastUpdated) GetDesktopVersionInfo()
{
    try
    {
        string baseDir = AppContext.BaseDirectory;
        string directDll = Path.Combine(baseDir, "SMART HOME.dll");
        string? targetDll = File.Exists(directDll) ? directDll : null;

        if (targetDll == null)
        {
            var cur = new DirectoryInfo(baseDir);
            for (int i = 0; i < 6 && cur != null; i++)
            {
                string wpfBin = Path.Combine(cur.FullName, "SMART HOME", "bin");
                if (Directory.Exists(wpfBin))
                {
                    targetDll = Directory.GetFiles(wpfBin, "SMART HOME.dll", SearchOption.AllDirectories)
                        .Where(f => !f.Contains("\\ref\\", StringComparison.OrdinalIgnoreCase) &&
                                    !f.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .FirstOrDefault();
                    if (targetDll != null) break;
                }
                cur = cur.Parent;
            }
        }

        if (targetDll != null && File.Exists(targetDll))
        {
            var fvi = FileVersionInfo.GetVersionInfo(targetDll);
            string? prodVer = fvi.ProductVersion?.Split('+')[0].Trim();
            string ver = !string.IsNullOrWhiteSpace(prodVer)
                ? (prodVer.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? prodVer : "v" + prodVer)
                : $"v{fvi.FileMajorPart}.{fvi.FileMinorPart}.{fvi.FileBuildPart}";

            string updated = File.GetLastWriteTime(targetDll).ToString("dd MMM yyyy, HH:mm", new CultureInfo("id-ID"));
            return (ver, updated);
        }
    }
    catch { }

    return ("v1.0.0", "-");
}

// ==================== KONEKSI MQTT BROKER ====================
var mqttFactory = new MqttClientFactory();
var mqttClient = mqttFactory.CreateMqttClient();

async Task PublishMqttStateAsync(string subTopic, string value)
{
    if (!mqttClient.IsConnected) return;
    try
    {
        var msg = new MqttApplicationMessageBuilder()
            .WithTopic($"{topicPrefix}/state/{subTopic}")
            .WithPayload(value)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(true) // Retain: tersimpan di cloud agar HP Android langsung terima saat buka
            .Build();
        await mqttClient.PublishAsync(msg);
    }
    catch { }
}

async Task PublishMqttCommandAsync(string subTopic, string value)
{
    if (!mqttClient.IsConnected) return;
    try
    {
        var msg = new MqttApplicationMessageBuilder()
            .WithTopic($"{topicPrefix}/cmd/{subTopic}")
            .WithPayload(value)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        await mqttClient.PublishAsync(msg);
    }
    catch { }
}

// Terima update status & perintah dari ESP32, Android, atau Desktop lewat MQTT
mqttClient.ApplicationMessageReceivedAsync += args =>
{
    try
    {
        if (args?.ApplicationMessage == null) return Task.CompletedTask;

        string topic = args.ApplicationMessage.Topic ?? string.Empty;
        string val = args.ApplicationMessage.ConvertPayloadToString()?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(topic)) return Task.CompletedTask;

        // Jembatan otomatis: jika ada 'cmd/', teruskan statusnya ke 'state/'
        if (topic.StartsWith($"{topicPrefix}/cmd/"))
        {
            string sub = topic.Substring($"{topicPrefix}/cmd/".Length);
            _ = PublishMqttStateAsync(sub, val);
        }

        lock (stateLock)
        {
            bool stateChanged = false;

            if (topic.EndsWith("/suhu") && double.TryParse(val, out double s)) { houseState.Suhu = s; stateChanged = true; }
            else if (topic.EndsWith("/kelembapan") && int.TryParse(val, out int h)) { houseState.Kelembapan = h; stateChanged = true; }
            else if (topic.EndsWith("/lamp")) { houseState.IsLampOn = val == "ON"; stateChanged = true; }
            else if (topic.EndsWith("/pump")) { houseState.IsPumpOn = val == "ON"; stateChanged = true; }
            else if (topic.EndsWith("/fan")) { houseState.IsFanOn = val == "ON"; stateChanged = true; }
            else if (topic.EndsWith("/ac")) { houseState.IsAcOn = val == "ON"; stateChanged = true; }
            else if (topic.EndsWith("/ac_temp") && int.TryParse(val, out int t)) { houseState.AcTemp = Math.Clamp(t, 16, 30); stateChanged = true; }
            else if (topic.EndsWith("/lock")) { houseState.IsDoorLocked = val == "LOCK"; stateChanged = true; }
            else if (topic.EndsWith("/pln_watt") && int.TryParse(val, out int pln)) { houseState.HouseCapacityWatt = pln; stateChanged = true; }
            else if (topic.EndsWith("/total_watt") && int.TryParse(val, out int tw)) { houseState.CurrentTotalWatt = tw; stateChanged = true; }
            else if (topic.EndsWith("/schedules_json"))
            {
                try
                {
                    var list = JsonSerializer.Deserialize<List<ScheduleDto>>(val);
                    if (list != null) { houseState.Schedules = list; stateChanged = true; }
                }
                catch { }
            }

            if (stateChanged)
            {
                if (!topic.EndsWith("/total_watt"))
                    RecalculateWatt(houseState);

                SaveState(stateFilePath, houseState);
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[MQTT RX ERROR] {ex.Message}");
    }

    return Task.CompletedTask;
};

_ = Task.Run(async () =>
{
    while (true)
    {
        try
        {
            if (!mqttClient.IsConnected)
            {
                var opts = new MqttClientOptionsBuilder()
                    .WithTcpServer(mqttHost, mqttPort)
                    .WithClientId($"dinishome_server_{Guid.NewGuid():N}"[..24])
                    .WithCleanStart(true)
                    .Build();
                await mqttClient.ConnectAsync(opts);

                await mqttClient.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f.WithTopic($"{topicPrefix}/state/#"))
                    .WithTopicFilter(f => f.WithTopic($"{topicPrefix}/cmd/#"))
                    .Build());

                // KUNCI PENTING: Begitu tersambung, langsung tanam nama rumah ke Cloud MQTT agar Android langsung tahu
                var (bTitle, bTagline) = GetEffectiveBranding();
                await PublishMqttStateAsync("house_title", bTitle);
                await PublishMqttStateAsync("house_tagline", bTagline);
                await PublishMqttStateAsync("branding_json", JsonSerializer.Serialize(new
                {
                    houseTitle = bTitle,
                    houseTagline = bTagline
                }));
            }
        }
        catch { }
        await Task.Delay(5000);
    }
});

// ==================== STATIC WEB (wwwroot/index.html) ====================
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "SAMEORIGIN";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/", async () =>
{
    string p1 = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
    string p2 = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
    string? filePath = File.Exists(p1) ? p1 : (File.Exists(p2) ? p2 : null);

    if (filePath == null || new FileInfo(filePath).Length == 0)
        return Results.Content("<h2 style='font-family:sans-serif;color:red;'>Folder wwwroot/index.html belum dicopy ke SMART_HOME.Server!</h2>", "text/html; charset=utf-8");

    return Results.Content(await File.ReadAllTextAsync(filePath), "text/html; charset=utf-8");
});

// ==================== BRANDING JUDUL & TAGLINE DINAMIS (DARI ADMIN) ====================
app.MapGet("/api/branding", () =>
{
    var (title, tagline) = GetEffectiveBranding();
    var (dllVer, dllUpdated) = GetDesktopVersionInfo();
    lock (stateLock)
    {
        string ver = !string.IsNullOrWhiteSpace(houseState.AppVersion) ? houseState.AppVersion : dllVer;
        string upd = !string.IsNullOrWhiteSpace(houseState.LastUpdated) ? houseState.LastUpdated : dllUpdated;

        if (!string.IsNullOrWhiteSpace(dllVer) && dllVer != "v1.0.0" || string.IsNullOrWhiteSpace(houseState.AppVersion))
        {
            ver = dllVer;
            upd = dllUpdated;
        }

        return Results.Ok(new
        {
            houseTitle = title,
            houseTagline = tagline,
            appVersion = ver,
            lastUpdated = upd
        });
    }
});

app.MapPost("/api/branding", async (HttpContext ctx, BrandingReq req) =>
{
    if (!IsAuthorized(ctx, out _))
        return Results.Unauthorized();

    lock (stateLock)
    {
        if (!string.IsNullOrWhiteSpace(req.HouseTitle))
            houseState.HouseTitle = req.HouseTitle.Trim();
        if (!string.IsNullOrWhiteSpace(req.HouseTagline))
            houseState.HouseTagline = req.HouseTagline.Trim();
        if (!string.IsNullOrWhiteSpace(req.AppVersion))
            houseState.AppVersion = req.AppVersion.Trim();
        if (!string.IsNullOrWhiteSpace(req.LastUpdated))
            houseState.LastUpdated = req.LastUpdated.Trim();

        SaveState(stateFilePath, houseState);
    }

    // Tanam ke MQTT dengan Retain Flag agar HP Android & Web langsung menerima
    await PublishMqttStateAsync("house_title", houseState.HouseTitle);
    await PublishMqttStateAsync("house_tagline", houseState.HouseTagline);
    await PublishMqttStateAsync("branding_json", JsonSerializer.Serialize(new
    {
        houseTitle = houseState.HouseTitle,
        houseTagline = houseState.HouseTagline
    }));

    return Results.Ok(new
    {
        ok = true,
        houseTitle = houseState.HouseTitle,
        houseTagline = houseState.HouseTagline,
        appVersion = houseState.AppVersion,
        lastUpdated = houseState.LastUpdated
    });
});

// ==================== AUTH WHATSAPP OTP (WEB & APLIKASI HP) ====================
app.MapPost("/api/auth/send-otp", async (HttpContext ctx, WaPhoneReq req) =>
{
    string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    if (IsLocked(ip, out int waitSec))
        return Results.Json(new { ok = false, message = $"Terkunci {waitSec} detik." }, statusCode: 429);

    string phone = NormalizePhone(req.Phone);
    if (!IsPhoneAllowed(phone, houseState))
    {
        RegisterFail(ip);
        return Results.Json(new { ok = false, message = "Nomor WhatsApp tidak terdaftar di Whitelist." }, statusCode: 403);
    }

    if (string.IsNullOrWhiteSpace(houseState.WaToken) || houseState.WaToken == "ISI_TOKEN_FONNTE_ANDA")
        return Results.Json(new { ok = false, message = "WaToken belum diisi di Program.cs / smarthome_server_state.json." }, statusCode: 400);

    string otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
    otpStore[phone] = new OtpRecord(Sha256($"{otp}:{phone}"), DateTime.UtcNow.AddMinutes(2));

    var (title, _) = GetEffectiveBranding();
    string msg = $"🔐 *KODE OTP {title.ToUpper()}*\nKode login Anda: *{otp}*\nBerlaku 2 menit.";
    bool sent = await WhatsAppService.SendMessageAsync(houseState.WaToken, phone, msg);

    return sent
        ? Results.Ok(new { ok = true })
        : Results.Json(new { ok = false, message = "Gagal kirim OTP ke WA. Cek WaToken Fonnte." }, statusCode: 500);
});

app.MapPost("/api/auth/verify-otp", (HttpContext ctx, WaVerifyReq req) =>
{
    string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    if (IsLocked(ip, out int waitSec))
        return Results.Json(new { verified = false, message = $"Terkunci {waitSec} detik." }, statusCode: 429);

    string phone = NormalizePhone(req.Phone);
    if (!otpStore.TryGetValue(phone, out var rec) || DateTime.UtcNow > rec.ExpiresAt)
    {
        RegisterFail(ip);
        return Results.Json(new { verified = false, message = "OTP kedaluwarsa atau belum diminta." }, statusCode: 401);
    }

    if (Sha256($"{req.Otp?.Trim()}:{phone}") != rec.Hash)
    {
        RegisterFail(ip);
        return Results.Json(new { verified = false, message = "Kode OTP salah!" }, statusCode: 401);
    }

    otpStore.TryRemove(phone, out _);
    attempts.TryRemove(ip, out _);

    string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    sessions[token] = new SessionRecord($"WA: +{phone}", DateTime.UtcNow.AddDays(7));

    ctx.Response.Cookies.Append(SessionCookie, token, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = ctx.Request.IsHttps,
        Expires = DateTimeOffset.UtcNow.AddMinutes(30)
    });

    return Results.Ok(new { verified = true, token });
});

app.MapPost("/api/auth/logout", (HttpContext ctx) =>
{
    if (ctx.Request.Cookies.TryGetValue(SessionCookie, out var tok)) sessions.TryRemove(tok, out _);
    ctx.Response.Cookies.Delete(SessionCookie);
    return Results.Ok(new { ok = true });
});

// ==================== AUTH LINK TOKEN WHATSAPP ====================
app.MapPost("/api/auth/request-wa", async (HttpRequest req, WaLoginReq body) =>
{
    string baseUrl = !string.IsNullOrWhiteSpace(body.BaseUrl)
        ? body.BaseUrl
        : $"{req.Scheme}://{req.Host}";

    var (title, _) = GetEffectiveBranding();
    var res = await WhatsAppAuthService.RequestLoginLinkAsync(
        body.Phone, baseUrl, body.AppSource ?? title);

    return Results.Ok(new
    {
        success = res.Success,
        message = res.Message,
        sessionId = res.SessionId,
        customerName = res.CustomerName
    });
});

app.MapGet("/api/auth/verify", (HttpContext ctx, string token) =>
{
    var res = WhatsAppAuthService.VerifyToken(token);
    string title = res.Valid ? "✅ Verifikasi Berhasil!" : "❌ Link Tidak Valid";
    string color = res.Valid ? "#00FF66" : "#FF5252";
    string sub = res.Valid
        ? "Aplikasi Smart Home Anda akan otomatis masuk dalam beberapa detik. Anda boleh menutup halaman ini atau buka dashboard web di bawah."
        : res.Message;

    if (res.Valid && res.Session != null)
    {
        string authToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        sessions[authToken] = new SessionRecord($"WA: +{res.Session.Phone}", DateTime.UtcNow.AddDays(7));
        ctx.Response.Cookies.Append(SessionCookie, authToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7)
        });
    }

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

app.MapGet("/api/auth/status", (HttpContext ctx, string sessionId) =>
{
    var st = WhatsAppAuthService.GetSessionStatus(sessionId);
    string? authToken = null;
    if (st.IsVerified && !st.IsExpired)
    {
        authToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        sessions[authToken] = new SessionRecord($"WA: +{st.Phone}", DateTime.UtcNow.AddDays(7));
        ctx.Response.Cookies.Append(SessionCookie, authToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7)
        });
    }

    return Results.Ok(new
    {
        exists = st.Exists,
        verified = st.IsVerified,
        expired = st.IsExpired,
        customerName = st.CustomerName,
        phone = st.Phone,
        token = authToken
    });
});

app.MapPost("/api/auth/verify-code", (HttpContext ctx, WaVerifyCodeReq body) =>
{
    var res = WhatsAppAuthService.VerifyToken(body.Token);
    string? authToken = null;
    if (res.Valid && res.Session != null)
    {
        authToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        sessions[authToken] = new SessionRecord($"WA: +{res.Session.Phone}", DateTime.UtcNow.AddDays(7));
        ctx.Response.Cookies.Append(SessionCookie, authToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7)
        });
    }

    return Results.Ok(new
    {
        success = res.Valid,
        message = res.Message,
        customerName = res.Session?.CustomerName ?? "",
        phone = res.Session?.Phone ?? "",
        token = authToken
    });
});

// ==================== ENDPOINT UNTUK WEB, DESKTOP & APLIKASI HP ====================
app.MapGet("/api/status", (HttpContext ctx) =>
{
    if (!IsAuthorized(ctx, out string user)) return Results.Unauthorized();
    var (title, tagline) = GetEffectiveBranding();
    lock (stateLock)
    {
        return Results.Ok(new
        {
            user,
            houseTitle = title,
            houseTagline = tagline,
            suhu = houseState.Suhu,
            kelembapan = houseState.Kelembapan,
            isLampOn = houseState.IsLampOn,
            isPumpOn = houseState.IsPumpOn,
            isAcOn = houseState.IsAcOn,
            acTemp = houseState.AcTemp,
            isFanOn = houseState.IsFanOn,
            isDoorLocked = houseState.IsDoorLocked,
            currentTotalWatt = houseState.CurrentTotalWatt,
            houseCapacityWatt = houseState.HouseCapacityWatt,
            isOverloaded = houseState.IsOverloaded,
            cameras = houseState.Cameras,
            schedules = houseState.Schedules
        });
    }
});

app.MapPost("/api/devices/toggle", async (HttpContext ctx, DeviceActionReq req) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();

    string? cmdTopic = null, cmdVal = null;
    lock (stateLock)
    {
        switch (req.Device?.ToLowerInvariant())
        {
            case "lamp":
                houseState.IsLampOn = !houseState.IsLampOn;
                cmdTopic = "lamp"; cmdVal = houseState.IsLampOn ? "ON" : "OFF"; break;
            case "pump":
                houseState.IsPumpOn = !houseState.IsPumpOn;
                cmdTopic = "pump"; cmdVal = houseState.IsPumpOn ? "ON" : "OFF"; break;
            case "fan":
                houseState.IsFanOn = !houseState.IsFanOn;
                cmdTopic = "fan"; cmdVal = houseState.IsFanOn ? "ON" : "OFF"; break;
            case "ac":
                houseState.IsAcOn = !houseState.IsAcOn;
                cmdTopic = "ac"; cmdVal = houseState.IsAcOn ? "ON" : "OFF"; break;
            case "ac_up":
                houseState.AcTemp = Math.Min(30, houseState.AcTemp + 1);
                cmdTopic = "ac_temp"; cmdVal = houseState.AcTemp.ToString(); break;
            case "ac_down":
                houseState.AcTemp = Math.Max(16, houseState.AcTemp - 1);
                cmdTopic = "ac_temp"; cmdVal = houseState.AcTemp.ToString(); break;
            case "lock":
                houseState.IsDoorLocked = !houseState.IsDoorLocked;
                cmdTopic = "lock"; cmdVal = houseState.IsDoorLocked ? "LOCK" : "UNLOCK"; break;
        }
        RecalculateWatt(houseState);
        SaveState(stateFilePath, houseState);
    }

    if (cmdTopic != null && cmdVal != null)
    {
        await PublishMqttCommandAsync(cmdTopic, cmdVal);
        await PublishMqttStateAsync(cmdTopic, cmdVal);
    }
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/agenda/add", (HttpContext ctx, AgendaAddReq req) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(req.Title)) return Results.BadRequest(new { ok = false, message = "Judul wajib diisi." });

    lock (stateLock)
    {
        houseState.Schedules.Add(new ScheduleDto
        {
            Time = req.Time?.Trim() ?? "07:00",
            Title = req.Title.Trim(),
            Category = req.Category?.Trim() ?? "Keluarga",
            IsActive = true
        });
        SaveState(stateFilePath, houseState);
    }
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/agenda/delete", (HttpContext ctx, AgendaDeleteReq req) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();
    lock (stateLock)
    {
        houseState.Schedules.RemoveAll(s => s.Time == req.Time && s.Title == req.Title);
        SaveState(stateFilePath, houseState);
    }
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/agenda/trigger", async (HttpContext ctx, AgendaDeleteReq req) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();
    var (title, _) = GetEffectiveBranding();
    string msg;
    lock (stateLock)
    {
        msg = $"🔔 *PENGINGAT AGENDA {title.ToUpper()}*\n🕒 Jam: *{req.Time} WIB*\n📅 Kegiatan: *{req.Title}*\n⚡ Daya Aktif: {houseState.CurrentTotalWatt} W / {houseState.HouseCapacityWatt} W";
    }
    bool sent = await WhatsAppService.SendMessageAsync(houseState.WaToken, houseState.WaTargetPhone, msg);
    return sent ? Results.Ok(new { ok = true }) : Results.Json(new { ok = false, message = "Gagal kirim WA." }, statusCode: 500);
});

app.MapPost("/api/report/wa", async (HttpContext ctx) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();
    var (title, _) = GetEffectiveBranding();
    string msg;
    lock (stateLock)
    {
        msg = $"🔔 *LAPORAN {title.ToUpper()}*\n🌡 Suhu: {houseState.Suhu}°C | Kelembapan: {houseState.Kelembapan}%\n" +
              $"💡 Lampu: {(houseState.IsLampOn ? "ON" : "OFF")} | ❄ AC: {(houseState.IsAcOn ? $"{houseState.AcTemp}°C" : "OFF")}\n" +
              $"🚰 Pompa: {(houseState.IsPumpOn ? "ON" : "OFF")} | 🔒 Pintu: {(houseState.IsDoorLocked ? "Terkunci" : "Terbuka")}\n" +
              $"⚡ Beban: {houseState.CurrentTotalWatt} W / {houseState.HouseCapacityWatt} W";
    }
    bool sent = await WhatsAppService.SendMessageAsync(houseState.WaToken, houseState.WaTargetPhone, msg);
    return sent ? Results.Ok(new { ok = true }) : Results.Json(new { ok = false, message = "Gagal kirim WA." }, statusCode: 500);
});

app.MapPost("/api/cctv/toggle", (HttpContext ctx, CctvToggleReq req) =>
{
    if (!IsAuthorized(ctx, out _)) return Results.Unauthorized();
    lock (stateLock)
    {
        var cam = houseState.Cameras.FirstOrDefault(c => c.Id == req.Id);
        if (cam != null)
        {
            cam.IsStreaming = !cam.IsStreaming;
            SaveState(stateFilePath, houseState);
        }
    }
    return Results.Ok(new { ok = true });
});

app.Run();

// ==================== HELPER ====================
bool IsAuthorized(HttpContext ctx, out string user)
{
    user = "";

    // 1. Kunci Rahasia Desktop WPF
    if (ctx.Request.Headers.TryGetValue("X-Desktop-Key", out var dk) && dk == desktopApiKey)
    {
        user = "Desktop WPF";
        return true;
    }

    // 2. BEBAS AKSES UNTUK JARINGAN SENDIRI: Localhost, Wi-Fi 192.168.x.x, dan Tailscale 100.110.x.x
    string clientIp = ctx.Connection.RemoteIpAddress?.ToString() ?? "";
    bool isLocal = ctx.Connection.RemoteIpAddress != null &&
                   (IPAddress.IsLoopback(ctx.Connection.RemoteIpAddress) ||
                    clientIp.StartsWith("192.168.") ||
                    clientIp.StartsWith("100.110.") ||
                    clientIp.StartsWith("127.0.0.1") ||
                    clientIp == "::1");
    if (isLocal)
    {
        user = "Local / Smart Home Client";
        return true;
    }

    // 3. Token Session untuk klien luar
    string? token = null;
    if (ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer "))
        token = ctx.Request.Headers.Authorization.ToString()["Bearer ".Length..].Trim();
    else if (ctx.Request.Cookies.TryGetValue(SessionCookie, out var ck))
        token = ck;

    if (token != null && sessions.TryGetValue(token, out var s) && DateTime.UtcNow <= s.ExpiresAt)
    {
        user = s.Identity;
        return true;
    }
    return false;
}

bool IsLocked(string ip, out int waitSec)
{
    waitSec = 0;
    if (attempts.TryGetValue(ip, out var rec) && rec.LockUntil > DateTime.UtcNow)
    {
        waitSec = (int)Math.Ceiling((rec.LockUntil - DateTime.UtcNow).TotalSeconds);
        return true;
    }
    return false;
}

void RegisterFail(string ip)
{
    var rec = attempts.GetOrAdd(ip, _ => new AttemptRecord(0, DateTime.MinValue));
    int count = rec.FailCount + 1;
    attempts[ip] = count >= 3 ? new AttemptRecord(0, DateTime.UtcNow.AddSeconds(60)) : new AttemptRecord(count, DateTime.MinValue);
}

static bool IsPhoneAllowed(string phone, ServerState st) =>
    !string.IsNullOrEmpty(phone) &&
    st.AllowedPhones.Concat((st.WaTargetPhone ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
      .Select(NormalizePhone).Contains(phone);

static string NormalizePhone(string? raw)
{
    string d = new((raw ?? "").Where(char.IsDigit).ToArray());
    return d.StartsWith('0') ? "62" + d[1..] : d;
}

static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

static void RecalculateWatt(ServerState s)
{
    s.CurrentTotalWatt = (s.IsLampOn ? 45 : 0) + (s.IsPumpOn ? 250 : 0) + (s.IsFanOn ? 55 : 0) + (s.IsAcOn ? 750 : 0);
    s.IsOverloaded = s.CurrentTotalWatt > s.HouseCapacityWatt;
}

static ServerState LoadState(string path)
{
    if (File.Exists(path))
    {
        try { return JsonSerializer.Deserialize<ServerState>(File.ReadAllText(path)) ?? new ServerState(); }
        catch { }
    }
    var def = new ServerState();
    SaveState(path, def);
    return def;
}

static void SaveState(string path, ServerState s)
{
    try
    {
        File.WriteAllText(path, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch { }
}

class ServerState
{
    public string HouseTitle { get; set; } = "Dini's Home";
    public string HouseTagline { get; set; } = "Rumahku Surgaku";
    public string AppVersion { get; set; } = "";
    public string LastUpdated { get; set; } = "";

    public string WaToken { get; set; } = "wtBZywgFq6zV2C5JbNCc";
    public string WaTargetPhone { get; set; } = "083816514500, 087726211813";
    public List<string> AllowedPhones { get; set; } = ["6283816514500", "6287726211813"];

    public double Suhu { get; set; } = 27;
    public int Kelembapan { get; set; } = 68;
    public bool IsLampOn { get; set; }
    public bool IsPumpOn { get; set; }
    public bool IsAcOn { get; set; }
    public int AcTemp { get; set; } = 24;
    public bool IsFanOn { get; set; }
    public bool IsDoorLocked { get; set; } = true;
    public int HouseCapacityWatt { get; set; } = 900;
    public int CurrentTotalWatt { get; set; }
    public bool IsOverloaded { get; set; }
    public List<CameraDto> Cameras { get; set; } = [new() { Id = 1, Name = "Depan Rumah", SourceType = "IP Camera", IsStreaming = false }];
    public List<ScheduleDto> Schedules { get; set; } = [new() { Time = "18:52", Title = "TEST", Category = "Sekolah", IsActive = true }];
}

class CameraDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string SourceType { get; set; } = "";
    public bool IsStreaming { get; set; }
}

class ScheduleDto
{
    public string Time { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public bool IsActive { get; set; }
}

record BrandingReq(string HouseTitle, string HouseTagline, string? AppVersion = null, string? LastUpdated = null);
record OtpRecord(string Hash, DateTime ExpiresAt);
record AttemptRecord(int FailCount, DateTime LockUntil);
record SessionRecord(string Identity, DateTime ExpiresAt);
record WaPhoneReq(string Phone);
record WaVerifyReq(string Phone, string Otp);
record DeviceActionReq(string Device);
record AgendaAddReq(string Time, string Title, string Category);
record AgendaDeleteReq(string Time, string Title);
record CctvToggleReq(int Id);
public record WaLoginReq(string Phone, string? BaseUrl, string? AppSource);
public record WaVerifyCodeReq(string Token);