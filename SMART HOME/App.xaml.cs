using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.IO.Compression; // Tambahkan ini jika belum ada

namespace SMART_HOME
{
    public partial class App : Application
    {
        // ==========================================
        // GANTI DUA VARIABEL INI SESUAI REPO ANDA
        // ==========================================
        private const string GITHUB_USER = "UsernameGitHubAnda"; // Contoh: "nama-anda"
        private const string GITHUB_REPO = "NamaRepoAnda";       // Contoh: "SMART-HOME"

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 1. Paksa WebBrowser WPF menggunakan Engine Edge/IE11 Modern
            SetWebBrowserEmulation();

            // 2. Jalankan form utama
            var window = new Views.AdminMasterView();
            window.Show();

            // 3. Cek pembaharuan GitHub di background (tanpa membuat window hang)
            await CheckForUpdatesAsync();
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

        private async Task CheckForUpdatesAsync()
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
                    Version currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 2, 0);

                    if (latestVersion > currentVersion)
                    {
                        var confirm = MessageBox.Show(
                            $"Versi baru ({tagName}) telah tersedia!\nVersi Anda saat ini: v{currentVersion.ToString(3)}\n\nApakah Anda ingin memperbarui sekarang?",
                            "Pembaruan Ditemukan",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);

                        if (confirm == MessageBoxResult.Yes)
                        {
                            string? downloadUrl = null;
                            string? fileName = null;

                            // Cari asset: prioritas file Desktop (.zip, .exe, .msi) dan bukan .apk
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
                                            break;
                                        }
                                    }
                                }
                            }

                            if (!string.IsNullOrEmpty(downloadUrl) && !string.IsNullOrEmpty(fileName))
                            {
                                await DownloadAndInstallUpdate(client, downloadUrl, fileName);
                            }
                            else
                            {
                                MessageBox.Show("File pembaruan Desktop tidak ditemukan di rilis GitHub.", "Info", MessageBoxButton.OK, MessageBoxImage.Warning);
                            }
                        }
                    }
                }
            }
            catch
            {
                // Silent fail jika offline / gagal koneksi
            }
        }

        private async Task DownloadAndInstallUpdate(HttpClient client, string url, string fileName)
        {
            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "SmartHomeUpdate");
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                Directory.CreateDirectory(tempDir);

                string tempFile = Path.Combine(tempDir, fileName);

                // Download file rilis
                byte[] fileBytes = await client.GetByteArrayAsync(url);
                await File.WriteAllBytesAsync(tempFile, fileBytes);

                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string currentExePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";
                string exeName = Path.GetFileName(currentExePath);

                if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    // Ekstrak isi ZIP ke folder temp
                    string extractFolder = Path.Combine(tempDir, "extracted");
                    ZipFile.ExtractToDirectory(tempFile, extractFolder);

                    // Buat file batch untuk menimpa file aplikasi saat proses WPF dimatikan
                    string batPath = Path.Combine(tempDir, "update.bat");
                    string batScript = $@"
@echo off
timeout /t 2 /nobreak > nul
xcopy ""{extractFolder}\*"" ""{appDir}"" /E /H /C /I /Y > nul
start """" ""{currentExePath}""
exit
";
                    await File.WriteAllTextAsync(batPath, batScript);

                    MessageBox.Show("Pembaruan berhasil diunduh. Aplikasi akan restart otomatis untuk memperbarui file.", "Pembaruan", MessageBoxButton.OK, MessageBoxImage.Information);

                    // Jalankan batch script di background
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
                    // Jika filenya Installer (.exe atau .msi)
                    MessageBox.Show("Pembaruan berhasil diunduh. Aplikasi akan ditutup untuk instalasi.", "Pembaruan", MessageBoxButton.OK, MessageBoxImage.Information);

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
                MessageBox.Show($"Gagal mendownload pembaruan: {ex.Message}", "Error Pembaruan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}