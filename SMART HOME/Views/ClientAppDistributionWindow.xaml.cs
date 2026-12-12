using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SMART_HOME.Models;
using SMART_HOME.Services;

namespace SMART_HOME.Views
{
    public partial class ClientAppDistributionWindow : Window
    {
        public ObservableCollection<CustomerLookupItem> CustomerLookup { get; set; } = new();
        public ObservableCollection<DistributionLogItem> Logs { get; set; } = new();

        private readonly string _customerDbPath = Path.Combine(AppContext.BaseDirectory, "customer_projects.json");
        private readonly string _logDbPath = Path.Combine(AppContext.BaseDirectory, "distribution_logs.json");

        // Token default cadangan jika pelanggan belum memiliki token khusus
        private const string DefaultServerFonnteToken = "TOKEN_DEFAULT_SERVER_ANDA";

        public ClientAppDistributionWindow()
        {
            InitializeComponent();
            LoadCustomers();
            LoadLogs();
            GenerateDefaultTemplate();
        }

        public class CustomerLookupItem
        {
            public string ProjectCode { get; set; } = string.Empty;
            public string CustomerName { get; set; } = string.Empty;
            public string PhoneNumber { get; set; } = string.Empty;
            public string Email { get; set; } = string.Empty;
            public string FonnteToken { get; set; } = string.Empty;
            public string DisplayName => $"{CustomerName} ({PhoneNumber})";
        }

        private void LoadCustomers()
        {
            CustomerLookup.Clear();
            if (File.Exists(_customerDbPath))
            {
                try
                {
                    string json = File.ReadAllText(_customerDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    if (list != null)
                    {
                        foreach (var c in list)
                        {
                            CustomerLookup.Add(new CustomerLookupItem
                            {
                                ProjectCode = c.ProjectCode,
                                CustomerName = c.CustomerName,
                                PhoneNumber = c.PhoneNumber,
                                Email = c.Email,
                                FonnteToken = c.FonnteToken ?? string.Empty
                            });
                        }
                    }
                }
                catch { }
            }

            CmbCustomers.ItemsSource = CustomerLookup;
            if (CustomerLookup.Count > 0)
                CmbCustomers.SelectedIndex = 0;
        }

        private void LoadLogs()
        {
            try
            {
                if (File.Exists(_logDbPath))
                {
                    string json = File.ReadAllText(_logDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<DistributionLogItem>>(json);
                    Logs = list ?? new ObservableCollection<DistributionLogItem>();
                }
                else
                {
                    Logs = new ObservableCollection<DistributionLogItem>();
                }

                DgLogs.ItemsSource = Logs;
                UpdateLogCount();
            }
            catch { }
        }

        private void SaveLogs()
        {
            try
            {
                string json = JsonSerializer.Serialize(Logs, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_logDbPath, json);
                UpdateLogCount();
            }
            catch { }
        }

        private void UpdateLogCount()
        {
            TxtLogCount.Text = $"{Logs.Count} Riwayat Pengiriman";
            EmptyLogState.Visibility = Logs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DgLogs.Visibility = Logs.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void CmbCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbCustomers.SelectedItem is CustomerLookupItem cust)
            {
                TxtTargetPhone.Text = cust.PhoneNumber;
                TxtTargetEmail.Text = cust.Email;
                // Isi token Fonnte dinamis milik pelanggan ini
                TxtFonnteToken.Text = string.IsNullOrWhiteSpace(cust.FonnteToken) ? DefaultServerFonnteToken : cust.FonnteToken;
                GenerateDefaultTemplate();
            }
        }

        private void TxtUrls_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) GenerateDefaultTemplate();
        }

        private void BtnResetTemplate_Click(object sender, RoutedEventArgs e) => GenerateDefaultTemplate();

        private void GenerateDefaultTemplate()
        {
            string name = (CmbCustomers.SelectedItem as CustomerLookupItem)?.CustomerName ?? "Pelanggan";
            string webUrl = TxtWebUrl?.Text.Trim() ?? "http://localhost:5000";
            string apkUrl = TxtApkUrl?.Text.Trim() ?? "http://localhost:5000/app.apk";
            string version = TxtAppVersion?.Text.Trim() ?? "1.2.0";

            TxtMessageTemplate.Text =
$"Halo Bpk/Ibu *{name}*,\n\n" +
$"Terima kasih telah menggunakan sistem *Dini's Smart Home Control*.\n" +
$"Berikut adalah akses kontrol perangkat rumah Anda:\n\n" +
$"🌐 *DASHBOARD WEB KONTROL:*\n{webUrl}\n\n" +
$"📱 *DOWNLOAD APK ANDROID (v{version}):*\n{apkUrl}\n\n" +
$"*Panduan Cepat:*\n" +
$"1. Buka tautan Web dari browser HP/Laptop untuk kontrol langsung.\n" +
$"2. Klik link APK untuk memasang aplikasi di ponsel Android Anda.\n\n" +
$"_Salam, Tim Dini's Smart Home Project._";
        }

        // ==================== SIMPAN TOKEN FONNTE KE DATABASE PELANGGAN ====================
        private void BtnSaveTokenToCustomer_Click(object sender, RoutedEventArgs e)
        {
            if (CmbCustomers.SelectedItem is not CustomerLookupItem selectedCust)
            {
                MessageBox.Show("Pilih pelanggan terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string token = TxtFonnteToken.Text.Trim();

            try
            {
                if (File.Exists(_customerDbPath))
                {
                    string json = File.ReadAllText(_customerDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    var target = list?.FirstOrDefault(c => c.ProjectCode == selectedCust.ProjectCode);
                    if (target != null)
                    {
                        target.FonnteToken = token;
                        File.WriteAllText(_customerDbPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
                        selectedCust.FonnteToken = token;
                        MessageBox.Show($"Token Fonnte khusus pelanggan '{selectedCust.CustomerName}' berhasil disimpan!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal menyimpan token: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ==================== KIRIM WHATSAPP VIA API FONNTE (BACKGROUND) ====================
        private async void BtnSendWhatsApp_Click(object sender, RoutedEventArgs e)
        {
            string phone = TxtTargetPhone.Text.Trim();
            string token = TxtFonnteToken.Text.Trim();
            string message = TxtMessageTemplate.Text.Trim();
            string custName = (CmbCustomers.SelectedItem as CustomerLookupItem)?.CustomerName ?? "Pelanggan";

            if (string.IsNullOrWhiteSpace(phone))
            {
                MessageBox.Show("Nomor WhatsApp tujuan wajib diisi!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                MessageBox.Show("Token Fonnte belum diisi!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Mouse.OverrideCursor = Cursors.Wait;

            try
            {
                // Eksekusi API Fonnte murni di background (tanpa membuka browser)
                bool isSent = await WhatsAppService.SendMessageAsync(token, phone, message);

                string statusText = isSent ? "Terkirim" : "Gagal";

                // Catat History Lengkap
                var logItem = new DistributionLogItem
                {
                    CustomerName = custName,
                    TargetDestination = phone,
                    Channel = "WhatsApp (Fonnte)",
                    TokenUsed = token,
                    MessageContent = message,
                    Status = statusText,
                    ResponseDetails = isSent ? "Pesan diterima gateway Fonnte" : "API menolak request (Cek token/device)",
                    Timestamp = DateTime.Now
                };

                Logs.Insert(0, logItem);
                SaveLogs();

                if (isSent)
                {
                    MessageBox.Show($"Pesan berhasil dikirim via Fonnte langsung ke nomor WA {phone}!", "Berhasil", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show("Pengiriman gagal! Pastikan token Fonnte aktif dan device WhatsApp di dashboard Fonnte terhubung (Connected).", "Gagal", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Terjadi kesalahan: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }

        // ==================== KIRIM VIA EMAIL ====================
        private void BtnSendEmail_Click(object sender, RoutedEventArgs e)
        {
            string email = TxtTargetEmail.Text.Trim();
            string message = TxtMessageTemplate.Text.Trim();
            string custName = (CmbCustomers.SelectedItem as CustomerLookupItem)?.CustomerName ?? "Pelanggan";

            if (string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
            {
                MessageBox.Show("Email tujuan tidak valid atau belum diisi!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string subject = Uri.EscapeDataString("Akses Kontrol & Download Aplikasi Dini's Smart Home");
                string body = Uri.EscapeDataString(message);
                string mailtoUrl = $"mailto:{email}?subject={subject}&body={body}";

                Process.Start(new ProcessStartInfo(mailtoUrl) { UseShellExecute = true });

                Logs.Insert(0, new DistributionLogItem
                {
                    CustomerName = custName,
                    TargetDestination = email,
                    Channel = "Email Client",
                    TokenUsed = "-",
                    MessageContent = message,
                    Status = "Terkirim (Email)",
                    Timestamp = DateTime.Now
                });

                SaveLogs();
                MessageBox.Show($"Email klien default berhasil dibuka untuk {email}!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal membuka email: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Tampilkan Isi Pesan Lengkap Saat Baris History Diklik
        private void DgLogs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgLogs.SelectedItem is DistributionLogItem log)
            {
                TxtHistoryDetailMessage.Text =
$"[LOG ID: {log.LogId} | STATUS: {log.Status}]\n" +
$"[PENERIMA: {log.CustomerName} ({log.TargetDestination})]\n" +
$"[SALURAN: {log.Channel} | TOKEN: {log.MaskedToken}]\n" +
$"[WAKTU: {log.TimestampDisplay}]\n\n" +
$"--- ISI LENGKAP PESAN ---\n{log.MessageContent}";
            }
        }

        // Bersihkan History
        private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
        {
            if (Logs.Count == 0) return;

            if (MessageBox.Show("Apakah Anda yakin ingin menghapus seluruh riwayat pengiriman?", "Konfirmasi", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Logs.Clear();
                SaveLogs();
                TxtHistoryDetailMessage.Text = "Belum ada riwayat yang dipilih.";
            }
        }
    }
}