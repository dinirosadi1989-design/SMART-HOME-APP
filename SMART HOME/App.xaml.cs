using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

namespace SMART_HOME
{
    public partial class App : Application
    {
        private const string GITHUB_USER = "dinirosadi1989-design";
        private const string GITHUB_REPO = "SMART-HOME-APP";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 1. Paksa WebBrowser WPF menggunakan Engine Edge/IE11 Modern
            SetWebBrowserEmulation();

            // 2. Jalankan AdminMasterView (tanpa login WA & tanpa notif update)
            var window = new Views.AdminMasterView();
            window.Show();
        }

        private static void SetWebBrowserEmulation()
        {
            try
            {
                string? processName = Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrEmpty(processName)) return;

                string appName = Path.GetFileName(processName);
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION");
                key.SetValue(appName, 11001, RegistryValueKind.DWord);
            }
            catch
            {
                // Abaikan jika tidak memiliki izin registry
            }
        }

        // Dipanggil oleh MainWindow saat masuk ke Aplikasi Desktop
        public static async Task CheckForUpdatesAsync(Window owner)
        {
            try
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SMART-HOME-App");

                string apiUrl = $"https://api.github.com/repos/{GITHUB_USER}/{GITHUB_REPO}/releases/latest";
                var response = await client.GetStringAsync(apiUrl);

                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                string? tagName = root.GetProperty("tag_name").GetString();
                if (string.IsNullOrWhiteSpace(tagName)) return;

                string cleanTag = tagName.TrimStart('v', 'V');

                if (Version.TryParse(cleanTag, out Version? latestVersion))
                {
                    Version currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 4, 0);

                    if (latestVersion > currentVersion)
                    {
                        string? downloadUrl = null;
                        string? fileName = null;
                        long assetSize = 0;

                        if (root.TryGetProperty("assets", out var assets))
                        {
                            foreach (var asset in assets.EnumerateArray())
                            {
                                string? name = asset.GetProperty("name").GetString();
                                if (name != null && !name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                                        name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                                    {
                                        downloadUrl = asset.GetProperty("browser_download_url").GetString();
                                        fileName = name;
                                        if (asset.TryGetProperty("size", out var sizeProp))
                                            assetSize = sizeProp.GetInt64();
                                        break;
                                    }
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(downloadUrl) || string.IsNullOrEmpty(fileName))
                            return;

                        string dateText = "-";
                        if (root.TryGetProperty("published_at", out var pubProp) &&
                            DateTimeOffset.TryParse(pubProp.GetString(), out DateTimeOffset pubDt))
                        {
                            dateText = pubDt.ToLocalTime().ToString("dd MMM yyyy, HH:mm", new CultureInfo("id-ID")) + " WIB";
                        }

                        string sizeText = assetSize > 0 ? $"{assetSize / (1024.0 * 1024.0):0.0} MB" : "-";
                        string releaseMeta = $"Dirilis: {dateText}  •  Ukuran: {sizeText}";
                        string currentVerText = $"v{currentVersion.ToString(3)}";

                        var updateDialog = new Views.UpdateNotificationWindow(
                            currentVerText,
                            tagName,
                            releaseMeta,
                            async (win) => await DownloadAndInstallUpdate(downloadUrl, fileName, assetSize, win));

                        if (owner != null && owner.IsVisible)
                            updateDialog.Owner = owner;

                        updateDialog.ShowDialog();
                    }
                }
            }
            catch
            {
                // Silent fail jika offline / gagal koneksi
            }
        }

        private static async Task DownloadAndInstallUpdate(string url, string fileName, long expectedSize, Views.UpdateNotificationWindow win)
        {
            try
            {
                using var downloadClient = new HttpClient();
                downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("SMART-HOME-App");

                string tempDir = Path.Combine(Path.GetTempPath(), "SmartHomeUpdate");
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);

                string tempFile = Path.Combine(tempDir, fileName);

                win.UpdateProgress(0, "Menghubungkan ke server GitHub...", "0%");

                using (var response = await downloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();

                    long totalBytes = response.Content.Headers.ContentLength ?? (expectedSize > 0 ? expectedSize : -1);
                    using var contentStream = await response.Content.ReadAsStreamAsync();
                    using var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                    var buffer = new byte[81920];
                    long totalRead = 0;
                    int bytesRead;

                    while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await fileStream.WriteAsync(buffer, 0, bytesRead);
                        totalRead += bytesRead;

                        double mbRead = totalRead / (1024.0 * 1024.0);
                        if (totalBytes > 0)
                        {
                            double pct = (double)totalRead / totalBytes * 100.0;
                            double mbTotal = totalBytes / (1024.0 * 1024.0);
                            win.UpdateProgress(pct, $"Mengunduh {fileName}...", $"{pct:0}%  ({mbRead:0.0} / {mbTotal:0.0} MB)");
                        }
                        else
                        {
                            win.UpdateProgress(50, $"Mengunduh {fileName}...", $"{mbRead:0.0} MB");
                        }
                    }
                }

                string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                string currentExePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";

                if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    win.UpdateProgress(100, "Mengekstrak file pembaruan...", "100%");

                    string extractFolder = Path.Combine(tempDir, "extracted");
                    await Task.Run(() => ZipFile.ExtractToDirectory(tempFile, extractFolder));

                    string batPath = Path.Combine(tempDir, "update.bat");
                    string batScript = $@"
@echo off
timeout /t 3 /nobreak > nul
xcopy ""{extractFolder}\*"" ""{appDir}"" /E /H /C /I /Y > nul
start """" ""{currentExePath}""
exit
";
                    await File.WriteAllTextAsync(batPath, batScript);

                    win.UpdateProgress(100, "✓ Selesai! Memulai ulang aplikasi...", "100%");
                    await Task.Delay(900);

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = batPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });

                    Current.Shutdown();
                }
                else
                {
                    win.UpdateProgress(100, "✓ Selesai! Membuka installer...", "100%");
                    await Task.Delay(700);

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = tempFile,
                        UseShellExecute = true
                    });

                    Current.Shutdown();
                }
            }
            catch (Exception ex)
            {
                win.ShowError($"Gagal mengunduh pembaruan: {ex.Message}");
            }
        }
    }
}