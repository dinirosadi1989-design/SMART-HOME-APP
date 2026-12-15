using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMART_HOME.Models;
using SMART_HOME.Services;

namespace SMART_HOME.Views
{
    public partial class CustomerManagementWindow : Window
    {
        private static readonly JsonSerializerOptions s_jsonOptions = new() { WriteIndented = true };

        public ObservableCollection<AdminCustomerProject> AllCustomers { get; set; } = [];
        private readonly string _dbPath = Path.Combine(AppContext.BaseDirectory, "customer_projects.json");
        private readonly AdminRealtimeService _realtime = new();
        private readonly AdminSecretsConfig _secrets;

        private AdminCustomerProject? _selectedCustomer = null;
        private AdminCustomerProject? _monitorCustomer = null;

        private readonly Dictionary<string, Dictionary<string, (string name, string platform, DateTime ts)>> _presenceByProject = [];
        private readonly List<(string projectCode, string line)> _allActivityLogs = [];

        public CustomerManagementWindow()
        {
            InitializeComponent();
            _secrets = _realtime.LoadSecrets();
            LoadSecretsToUi();
            LoadData();
            ClearForm();

            _realtime.ConnectionStateChanged += OnMqttConnectionChanged;
            _realtime.MessageReceived += OnMqttMessageReceived;
            _realtime.StartMqttMonitoring(AllCustomers.Select(c => c.MqttTopicPrefix));

            Closed += (_, _) => _realtime.Dispose();
        }

        // ==================== TAB SWITCHER ====================
        private void SwitchTab(int idx)
        {
            PanelCustomers.Visibility = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
            PanelLiveMonitor.Visibility = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
            PanelAdminSecrets.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
            SearchBoxBorder.Visibility = idx == 0 ? Visibility.Visible : Visibility.Collapsed;

            BtnTabCustomers.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 0 ? "#4E73DF" : "#1E243D"));
            BtnTabCustomers.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 0 ? "#FFFFFF" : "#8A92B2"));
            BtnTabMonitor.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 1 ? "#4E73DF" : "#1E243D"));
            BtnTabMonitor.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 1 ? "#FFFFFF" : "#8A92B2"));
            BtnTabSecrets.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 2 ? "#4E73DF" : "#1E243D"));
            BtnTabSecrets.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(idx == 2 ? "#FFFFFF" : "#8A92B2"));

            if (idx == 1 && _monitorCustomer == null && AllCustomers.Count > 0)
            {
                LstMonitorCustomers.SelectedIndex = 0;
            }
        }

        private void BtnTabCustomers_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
        private void BtnTabMonitor_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
        private void BtnTabSecrets_Click(object sender, RoutedEventArgs e) => SwitchTab(2);

        // ==================== LOAD / SAVE DATABASE ====================
        private void LoadData()
        {
            try
            {
                if (File.Exists(_dbPath))
                {
                    string json = File.ReadAllText(_dbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    AllCustomers = list ?? [];
                }
                else
                {
                    AllCustomers = [];
                }

                bool updated = false;
                foreach (var c in AllCustomers)
                {
                    if (string.IsNullOrWhiteSpace(c.ApiToken))
                    {
                        c.ApiToken = GenerateApiToken();
                        updated = true;
                    }
                    if (string.IsNullOrWhiteSpace(c.MqttTopicPrefix))
                    {
                        c.MqttTopicPrefix = "dinishome/dini_rahasia_99";
                        updated = true;
                    }
                }
                if (updated) SaveData();

                DgCustomers.ItemsSource = AllCustomers;
                LstMonitorCustomers.ItemsSource = AllCustomers;
                UpdateStatistics();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal memuat data pelanggan: {ex.Message}", "Kesalahan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveData()
        {
            try
            {
                string json = JsonSerializer.Serialize(AllCustomers, s_jsonOptions);
                File.WriteAllText(_dbPath, json);
                UpdateStatistics();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal menyimpan data: {ex.Message}", "Kesalahan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void UpdateStatistics()
        {
            TxtStatTotal.Text = AllCustomers.Count.ToString();
            TxtStatCompleted.Text = AllCustomers.Count(c => c.ProjectStatus == "Selesai & Aktif").ToString();
            TxtStatAppOnline.Text = AllCustomers.Count(c => c.IsAppOnline).ToString();
            TxtStatEspOnline.Text = AllCustomers.Count(c => c.IsEsp32Online).ToString();
            TxtTotalCount.Text = $"{AllCustomers.Count} Pelanggan Terdaftar";
            EmptyStatePanel.Visibility = AllCustomers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string GenerateApiToken()
        {
            string g = Guid.NewGuid().ToString("N").ToUpper();
            return $"SH-{g[..4]}-{g[4..8]}-{g[8..12]}";
        }

        private void ClearForm()
        {
            _selectedCustomer = null;
            string code = "PRJ-" + Guid.NewGuid().ToString("N")[..5].ToUpper();
            TxtProjectCode.Text = code;

            TxtName.Text = string.Empty;
            TxtPhone.Text = string.Empty;
            TxtEmail.Text = string.Empty;
            TxtAddress.Text = string.Empty;
            TxtApiToken.Text = GenerateApiToken();
            TxtMqttTopic.Text = "dinishome/" + code.ToLower();
            TxtHouseTitle.Text = "Smart Control Home";
            TxtHouseWatt.Text = "900";
            ChkWaEnabled.IsChecked = true;

            DpStartDate.SelectedDate = DateTime.Today;
            DpFinishDate.SelectedDate = DateTime.Today;
            CmbService.SelectedIndex = 0;
            TxtController.Text = "ESP32 8-Relay Module";
            TxtAppVersion.Text = "1.0.25";
            CmbStatus.SelectedIndex = 0;

            DgCustomers.SelectedItem = null;
        }

        private void BtnClearForm_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(0);
            ClearForm();
        }

        private void BtnRegenToken_Click(object sender, RoutedEventArgs e)
        {
            TxtApiToken.Text = GenerateApiToken();
        }

        private void BtnCopyToken_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(TxtApiToken.Text))
            {
                Clipboard.SetText(TxtApiToken.Text);
                MessageBox.Show($"API Token disalin ke clipboard:\n{TxtApiToken.Text}", "Tersalin", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtName.Text) || string.IsNullOrWhiteSpace(TxtPhone.Text))
            {
                MessageBox.Show("Nama Pelanggan dan Nomor WhatsApp wajib diisi!", "Validasi Input", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            DateTime startDate = DpStartDate.SelectedDate ?? DateTime.Today;
            DateTime? finishDate = DpFinishDate.SelectedDate;
            int capWatt = int.TryParse(TxtHouseWatt.Text.Trim(), out int w) ? w : 900;
            string topicPrefix = string.IsNullOrWhiteSpace(TxtMqttTopic.Text) ? "dinishome/dini_rahasia_99" : TxtMqttTopic.Text.Trim().TrimEnd('/');

            if (_selectedCustomer == null)
            {
                var newCust = new AdminCustomerProject
                {
                    ProjectCode = TxtProjectCode.Text,
                    FonnteToken = _secrets.MasterFonnteToken,
                    CustomerName = TxtName.Text.Trim(),
                    PhoneNumber = TxtPhone.Text.Trim(),
                    Email = TxtEmail.Text.Trim(),
                    Address = TxtAddress.Text.Trim(),
                    ApiToken = string.IsNullOrWhiteSpace(TxtApiToken.Text) ? GenerateApiToken() : TxtApiToken.Text.Trim(),
                    MqttTopicPrefix = topicPrefix,
                    HouseTitle = string.IsNullOrWhiteSpace(TxtHouseTitle.Text) ? "Smart Control Home" : TxtHouseTitle.Text.Trim(),
                    HouseCapacityWatt = capWatt,
                    IsWaNotifEnabled = ChkWaEnabled.IsChecked == true,
                    StartDate = startDate,
                    FinishDate = finishDate,
                    ServiceType = ((ComboBoxItem)CmbService.SelectedItem)?.Content?.ToString() ?? "Smart Home IoT",
                    ControllerDevice = TxtController.Text.Trim(),
                    InstalledAppVersion = TxtAppVersion.Text.Trim(),
                    ProjectStatus = ((ComboBoxItem)CmbStatus.SelectedItem)?.Content?.ToString() ?? "Selesai & Aktif"
                };

                AllCustomers.Add(newCust);
                _ = _realtime.SubscribePrefixAsync(newCust.MqttTopicPrefix);
                MessageBox.Show("Data pelanggan & API Token baru berhasil disimpan!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                _selectedCustomer.CustomerName = TxtName.Text.Trim();
                _selectedCustomer.PhoneNumber = TxtPhone.Text.Trim();
                _selectedCustomer.Email = TxtEmail.Text.Trim();
                _selectedCustomer.Address = TxtAddress.Text.Trim();
                _selectedCustomer.ApiToken = string.IsNullOrWhiteSpace(TxtApiToken.Text) ? GenerateApiToken() : TxtApiToken.Text.Trim();
                _selectedCustomer.MqttTopicPrefix = topicPrefix;
                _selectedCustomer.HouseTitle = string.IsNullOrWhiteSpace(TxtHouseTitle.Text) ? "Smart Control Home" : TxtHouseTitle.Text.Trim();
                _selectedCustomer.HouseCapacityWatt = capWatt;
                _selectedCustomer.IsWaNotifEnabled = ChkWaEnabled.IsChecked == true;
                _selectedCustomer.StartDate = startDate;
                _selectedCustomer.FinishDate = finishDate;
                _selectedCustomer.ServiceType = ((ComboBoxItem)CmbService.SelectedItem)?.Content?.ToString() ?? _selectedCustomer.ServiceType;
                _selectedCustomer.ControllerDevice = TxtController.Text.Trim();
                _selectedCustomer.InstalledAppVersion = TxtAppVersion.Text.Trim();
                _selectedCustomer.ProjectStatus = ((ComboBoxItem)CmbStatus.SelectedItem)?.Content?.ToString() ?? _selectedCustomer.ProjectStatus;

                _ = _realtime.SubscribePrefixAsync(_selectedCustomer.MqttTopicPrefix);
                DgCustomers.Items.Refresh();
                MessageBox.Show("Data pelanggan & konfigurasi berhasil diperbarui!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            SaveData();
            ClearForm();
        }

        private async void BtnSendTokenWa_Click(object sender, RoutedEventArgs e)
        {
            string phone = TxtPhone.Text.Trim();
            string name = TxtName.Text.Trim();
            string token = TxtApiToken.Text.Trim();
            string house = TxtHouseTitle.Text.Trim();
            string topic = TxtMqttTopic.Text.Trim();

            if (string.IsNullOrWhiteSpace(phone))
            {
                MessageBox.Show("Isi Nomor WhatsApp pelanggan terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string msg =
                "🏡 *AKSES SMART HOME — DINI'S PROJECT*\n" +
                $"Halo *{name}*,\n\n" +
                "Berikut detail konfigurasi Smart Home Anda:\n" +
                $"• Nama Rumah: *{house}*\n" +
                $"• Kode Project: *{TxtProjectCode.Text}*\n" +
                $"• API Token Anda: *{token}*\n" +
                $"• Jalur Cloud: *{topic}*\n\n" +
                "_Mohon jaga kerahasiaan API Token ini._";

            var (ok, detail) = await _realtime.SendWhatsAppAsync(_secrets.MasterFonnteToken, phone, msg);
            MessageBox.Show(detail, ok ? "WhatsApp Terkirim" : "Gagal Kirim WA", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCustomer == null)
            {
                MessageBox.Show("Pilih salah satu baris pelanggan di tabel terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show($"Hapus pelanggan '{_selectedCustomer.CustomerName}'?", "Konfirmasi Hapus", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
            {
                AllCustomers.Remove(_selectedCustomer);
                SaveData();
                ClearForm();
            }
        }

        private void DgCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgCustomers.SelectedItem is AdminCustomerProject cust)
            {
                _selectedCustomer = cust;
                TxtProjectCode.Text = cust.ProjectCode;
                TxtName.Text = cust.CustomerName;
                TxtPhone.Text = cust.PhoneNumber;
                TxtEmail.Text = cust.Email;
                TxtAddress.Text = cust.Address;
                TxtApiToken.Text = cust.ApiToken;
                TxtMqttTopic.Text = cust.MqttTopicPrefix;
                TxtHouseTitle.Text = cust.HouseTitle;
                TxtHouseWatt.Text = cust.HouseCapacityWatt.ToString();
                ChkWaEnabled.IsChecked = cust.IsWaNotifEnabled;
                DpStartDate.SelectedDate = cust.StartDate;
                DpFinishDate.SelectedDate = cust.FinishDate;
                TxtController.Text = cust.ControllerDevice;
                TxtAppVersion.Text = cust.InstalledAppVersion;

                SetComboText(CmbService, cust.ServiceType);
                SetComboText(CmbStatus, cust.ProjectStatus);
            }
        }

        private static void SetComboText(ComboBox cmb, string text)
        {
            foreach (ComboBoxItem item in cmb.Items)
            {
                if (item.Content?.ToString() == text)
                {
                    cmb.SelectedItem = item;
                    break;
                }
            }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            string keyword = TxtSearch.Text.Trim();
            if (string.IsNullOrWhiteSpace(keyword))
            {
                DgCustomers.ItemsSource = AllCustomers;
            }
            else
            {
                DgCustomers.ItemsSource = AllCustomers.Where(c =>
                    (c.CustomerName ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.PhoneNumber ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.Email ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.ProjectCode ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.ApiToken ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase)
                ).ToList();
            }
        }

        // ==================== LIVE MONITORING & AKTIVITAS REAL-TIME ====================
        private void OnMqttConnectionChanged(bool connected)
        {
            Dispatcher.Invoke(() =>
            {
                TxtMqttAdminBadge.Text = connected ? "🟢 Cloud Monitoring Aktif" : "🔴 Terputus (Menghubungkan...)";
                TxtMqttAdminBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(connected ? "#1CC88A" : "#E74A3B"));
            });
        }

        private void OnMqttMessageReceived(string topic, string payload)
        {
            Dispatcher.Invoke(() =>
            {
                var matchedCustomers = AllCustomers.Where(c =>
                    !string.IsNullOrWhiteSpace(c.MqttTopicPrefix) &&
                    topic.StartsWith(c.MqttTopicPrefix.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)
                ).ToList();

                foreach (var cust in matchedCustomers)
                {
                    string prefix = cust.MqttTopicPrefix.TrimEnd('/') + "/";
                    string sub = topic[prefix.Length..];

                    if (sub.StartsWith("presence/"))
                    {
                        string uid = sub["presence/".Length..];
                        if (!_presenceByProject.ContainsKey(cust.ProjectCode))
                            _presenceByProject[cust.ProjectCode] = [];

                        if (string.IsNullOrWhiteSpace(payload))
                        {
                            _presenceByProject[cust.ProjectCode].Remove(uid);
                        }
                        else
                        {
                            try
                            {
                                using var doc = JsonDocument.Parse(payload);
                                string uName = doc.RootElement.TryGetProperty("name", out var n) ? (n.GetString() ?? "Keluarga") : "Keluarga";
                                string uPlat = doc.RootElement.TryGetProperty("platform", out var p) ? (p.GetString() ?? "Web") : "Web";
                                _presenceByProject[cust.ProjectCode][uid] = (uName, uPlat, DateTime.Now);
                            }
                            catch { }
                        }

                        var activeUsers = _presenceByProject[cust.ProjectCode].Values
                            .Where(u => (DateTime.Now - u.ts).TotalSeconds < 60)
                            .Select(u => $"{u.name} ({u.platform})")
                            .ToList();

                        cust.IsAppOnline = activeUsers.Count > 0;
                        cust.OnlineUsersText = activeUsers.Count > 0 ? string.Join(", ", activeUsers) : "Tidak ada pengguna aktif";
                    }
                    else if (sub == "state/controller_hb")
                    {
                        cust.IsEsp32Online = true;
                    }
                    else if (sub == "state/controller")
                    {
                        cust.IsEsp32Online = payload.Trim() == "ONLINE";
                    }
                    else if (sub == "state/suhu" && double.TryParse(payload, out double s))
                    {
                        cust.LiveSuhu = s;
                        cust.IsEsp32Online = true;
                    }
                    else if (sub == "state/kelembapan" && double.TryParse(payload, out double h))
                    {
                        cust.LiveKelembapan = h;
                    }
                    else if (sub == "state/total_watt" && int.TryParse(payload, out int tw))
                    {
                        cust.LiveTotalWatt = tw;
                    }
                    else if (sub == "state/pln_watt" && int.TryParse(payload, out int pw))
                    {
                        cust.HouseCapacityWatt = pw;
                    }
                    else if (sub == "state/house_title" && !string.IsNullOrWhiteSpace(payload))
                    {
                        cust.HouseTitle = payload;
                    }
                    else if (sub == "state/lamp")
                    {
                        cust.LiveLampText = payload == "ON" ? "Menyala" : "Padam";
                    }
                    else if (sub == "state/lamp_badge" && !string.IsNullOrWhiteSpace(payload))
                    {
                        cust.LiveLampText = payload;
                    }
                    else if (sub == "state/ac")
                    {
                        cust.LiveAcText = payload == "ON" ? "Menyala" : "Mati";
                    }
                    else if (sub == "state/ac_temp")
                    {
                        if (cust.LiveAcText.StartsWith("Menyala") || cust.LiveAcText.Contains("°C"))
                            cust.LiveAcText = $"Menyala ({payload}°C)";
                    }
                    else if (sub == "state/fan")
                    {
                        cust.LiveFanText = payload == "ON" ? "Menyala" : "Mati";
                    }
                    else if (sub == "state/pump")
                    {
                        cust.LivePumpText = payload == "ON" ? "Aktif" : "Mati";
                    }
                    else if (sub == "state/lock")
                    {
                        cust.LiveLockText = payload == "LOCK" ? "Terkunci 🔒" : "Terbuka 🔓";
                    }
                    else if (sub == "state/cctv_status")
                    {
                        cust.LiveCctvText = payload;
                    }
                    else if (sub == "state/devices_json" || sub == "cmd/devices_json")
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(payload);
                            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                cust.LiveDevices.Clear();
                                int totalWattCalc = 0;
                                int activeLamps = 0;
                                int totalLamps = 0;

                                foreach (var item in doc.RootElement.EnumerateArray())
                                {
                                    string cat = GetJsonStr(item, "Category");
                                    bool isOn = GetJsonBool(item, "IsActive", "Active", "IsOn");
                                    int watt = GetJsonInt(item, "Watt");

                                    if (isOn) totalWattCalc += watt;
                                    if (cat.Equals("Lampu", StringComparison.OrdinalIgnoreCase))
                                    {
                                        totalLamps++;
                                        if (isOn) activeLamps++;
                                    }

                                    cust.LiveDevices.Add(new CustomerDeviceSnapshot
                                    {
                                        Category = cat,
                                        DeviceName = GetJsonStr(item, "DeviceName", "Name"),
                                        Room = GetJsonStr(item, "Room"),
                                        PinArduino = GetJsonStr(item, "PinArduino", "Pin", "ArduinoPin", "GpioPin"),
                                        Watt = watt,
                                        IsActive = isOn
                                    });
                                }

                                cust.LiveTotalWatt = totalWattCalc;
                                if (totalLamps > 0)
                                    cust.LiveLampText = activeLamps > 0 ? $"{activeLamps} Nyala" : "Padam";
                            }
                        }
                        catch { }

                        if (sub == "cmd/devices_json")
                        {
                            string timeStr = DateTime.Now.ToString("HH:mm:ss");
                            string logLine = $"[{timeStr}] {cust.CustomerName}: ⚡ Mengubah daftar/saklar peralatan rumah";
                            cust.LastActivityText = logLine;
                            _allActivityLogs.Insert(0, (cust.ProjectCode, logLine));
                            if (_allActivityLogs.Count > 150) _allActivityLogs.RemoveAt(_allActivityLogs.Count - 1);
                            RefreshActivityLogUi();
                        }
                    }
                    else if (sub.StartsWith("cmd/") && sub != "cmd/request_sync")
                    {
                        string cmdName = sub["cmd/".Length..];
                        if (cmdName == "lamp") cust.LiveLampText = payload == "ON" ? "Menyala" : "Padam";
                        else if (cmdName == "fan") cust.LiveFanText = payload == "ON" ? "Menyala" : "Mati";
                        else if (cmdName == "pump") cust.LivePumpText = payload == "ON" ? "Aktif" : "Mati";
                        else if (cmdName == "ac") cust.LiveAcText = payload == "ON" ? "Menyala" : "Mati";
                        else if (cmdName == "ac_temp") cust.LiveAcText = $"Menyala ({payload}°C)";
                        else if (cmdName == "lock") cust.LiveLockText = payload == "LOCK" ? "Terkunci 🔒" : "Terbuka 🔓";

                        string actionLabel = cmdName switch
                        {
                            "lamp" => $"💡 Lampu -> {payload}",
                            "fan" => $"🌀 Kipas -> {payload}",
                            "pump" => $"💧 Pompa Air -> {payload}",
                            "ac" => $"❄️ AC -> {payload}",
                            "ac_temp" => $"❄️ Suhu AC -> {payload}°C",
                            "lock" => $"🔐 Pintu -> {payload}",
                            "gate" => $"🚧 Pagar Gate -> {payload}",
                            "pln_capacity" => $"⚡ Atur daya PLN -> {payload} W",
                            _ => $"⚙️ {cmdName} -> {payload}"
                        };

                        string timeStr = DateTime.Now.ToString("HH:mm:ss");
                        string logLine = $"[{timeStr}] {cust.CustomerName}: {actionLabel}";
                        cust.LastActivityText = logLine;

                        _allActivityLogs.Insert(0, (cust.ProjectCode, logLine));
                        if (_allActivityLogs.Count > 150) _allActivityLogs.RemoveAt(_allActivityLogs.Count - 1);
                        RefreshActivityLogUi();

                        if (_secrets.ForwardCustomerActivityToAdminWa && !string.IsNullOrWhiteSpace(_secrets.AdminWaNumber))
                        {
                            _ = _realtime.SendWhatsAppAsync(_secrets.MasterFonnteToken, _secrets.AdminWaNumber,
                                $"📡 *AKTIVITAS PELANGGAN*\n👤 *{cust.CustomerName}* ({cust.HouseTitle})\n⚡ {actionLabel}\n🕒 {timeStr} WIB");
                        }
                    }

                    if (_monitorCustomer == cust) RenderMonitorDetails(cust);
                }

                UpdateStatistics();
            });
        }

        private static bool TryGetPropIgnoreCase(JsonElement el, string name, out JsonElement val)
        {
            if (el.TryGetProperty(name, out val)) return true;
            foreach (var prop in el.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    val = prop.Value;
                    return true;
                }
            }
            val = default;
            return false;
        }

        private static string GetJsonStr(JsonElement el, params string[] keys)
        {
            foreach (var k in keys)
                if (TryGetPropIgnoreCase(el, k, out var v) && v.ValueKind != JsonValueKind.Null)
                    return v.ToString();
            return "";
        }

        private static int GetJsonInt(JsonElement el, params string[] keys)
        {
            foreach (var k in keys)
                if (TryGetPropIgnoreCase(el, k, out var v))
                {
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int num)) return num;
                    if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int parsed)) return parsed;
                }
            return 0;
        }

        private static bool GetJsonBool(JsonElement el, params string[] keys)
        {
            foreach (var k in keys)
                if (TryGetPropIgnoreCase(el, k, out var v))
                {
                    if (v.ValueKind == JsonValueKind.True) return true;
                    if (v.ValueKind == JsonValueKind.False) return false;
                    if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out bool b)) return b;
                }
            return false;
        }

        private void LstMonitorCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstMonitorCustomers.SelectedItem is AdminCustomerProject cust)
            {
                _monitorCustomer = cust;
                RenderMonitorDetails(cust);
                RefreshActivityLogUi();
            }
        }

        private void RenderMonitorDetails(AdminCustomerProject cust)
        {
            TxtMonHouseTitle.Text = cust.HouseTitle;
            TxtMonCustomerName.Text = $"Pemilik: {cust.CustomerName} • WA: {cust.PhoneNumber} • Kode: {cust.ProjectCode}";
            TxtMonTopic.Text = $"Topic: {cust.MqttTopicPrefix} • Token: {cust.ApiTokenMasked}";
            TxtMonOnlineUsers.Text = $"Pengguna Aktif: {cust.OnlineUsersText}";

            TxtMonAppBadge.Text = cust.AppOnlineLabel;
            TxtMonAppBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cust.AppOnlineColor));
            TxtMonEspBadge.Text = cust.EspOnlineLabel;
            TxtMonEspBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cust.EspOnlineColor));

            TxtMonTemp.Text = cust.LiveSuhuDisplay;
            TxtMonHum.Text = cust.LiveHumDisplay;
            TxtMonWatt.Text = cust.LiveWattDisplay;

            TxtMonLamp.Text = cust.LiveLampText;
            TxtMonAc.Text = cust.LiveAcText;
            TxtMonFan.Text = cust.LiveFanText;
            TxtMonPump.Text = cust.LivePumpText;
            TxtMonLock.Text = cust.LiveLockText;
            TxtMonCctv.Text = cust.LiveCctvText;

            DgMonDevices.ItemsSource = cust.LiveDevices;
        }

        private void RefreshActivityLogUi()
        {
            bool filterOnly = ChkFilterSelectedCustomer.IsChecked == true && _monitorCustomer != null;
            var items = _allActivityLogs
                .Where(x => !filterOnly || x.projectCode == _monitorCustomer!.ProjectCode)
                .Select(x => x.line)
                .ToList();
            LstLiveActivities.ItemsSource = items;
        }

        private void ChkFilterSelectedCustomer_Changed(object sender, RoutedEventArgs e) => RefreshActivityLogUi();

        private void BtnClearLiveLogs_Click(object sender, RoutedEventArgs e)
        {
            _allActivityLogs.Clear();
            RefreshActivityLogUi();
        }

        private async void BtnSendCustomWa_Click(object sender, RoutedEventArgs e)
        {
            if (_monitorCustomer == null)
            {
                MessageBox.Show("Pilih pelanggan di daftar sebelah kiri terlebih dahulu!", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string txt = TxtAdminWaMessage.Text.Trim();
            if (string.IsNullOrWhiteSpace(txt))
            {
                MessageBox.Show("Tulis isi pesan WhatsApp terlebih dahulu!", "Info", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var (ok, detail) = await _realtime.SendWhatsAppAsync(_secrets.MasterFonnteToken, _monitorCustomer.PhoneNumber,
                $"📢 *INFO ADMIN DINI'S PROJECT*\nHalo *{_monitorCustomer.CustomerName}*,\n\n{txt}");

            if (ok) TxtAdminWaMessage.Text = "";
            MessageBox.Show(detail, ok ? "Berhasil" : "Gagal", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        // ==================== PENGATURAN RAHASIA ADMIN ====================
        private void LoadSecretsToUi()
        {
            TxtSecretFonnteToken.Text = _secrets.MasterFonnteToken;
            TxtSecretAdminWa.Text = _secrets.AdminWaNumber;
            TxtSecretSmtpEmail.Text = _secrets.SmtpEmail;
            TxtSecretSmtpPass.Text = _secrets.SmtpAppPassword;
            TxtSecretMasterKey.Text = _secrets.MasterApiSecret;
            ChkForwardNotifToAdmin.IsChecked = _secrets.ForwardCustomerActivityToAdminWa;
        }

        private void BtnSaveSecrets_Click(object sender, RoutedEventArgs e)
        {
            _secrets.MasterFonnteToken = TxtSecretFonnteToken.Text.Trim();
            _secrets.AdminWaNumber = TxtSecretAdminWa.Text.Trim();
            _secrets.SmtpEmail = TxtSecretSmtpEmail.Text.Trim();
            _secrets.SmtpAppPassword = TxtSecretSmtpPass.Text.Trim();
            _secrets.MasterApiSecret = string.IsNullOrWhiteSpace(TxtSecretMasterKey.Text)
                ? "SH-ADMIN-" + Guid.NewGuid().ToString("N")[..12].ToUpper()
                : TxtSecretMasterKey.Text.Trim();
            _secrets.ForwardCustomerActivityToAdminWa = ChkForwardNotifToAdmin.IsChecked == true;

            _realtime.SaveSecrets(_secrets);
            MessageBox.Show("Pengaturan rahasia Admin berhasil disimpan ke admin_secrets.json!", "Tersimpan", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private async void BtnTestAdminWa_Click(object sender, RoutedEventArgs e)
        {
            var (ok, detail) = await _realtime.SendWhatsAppAsync(
                TxtSecretFonnteToken.Text.Trim(),
                TxtSecretAdminWa.Text.Trim(),
                $"✅ *TES KONEKSI ADMIN DINI'S PROJECT*\nGateway WhatsApp Admin aktif pada {DateTime.Now:dd/MM/yyyy HH:mm:ss} WIB.");

            MessageBox.Show(detail, ok ? "Sukses" : "Gagal", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
    }
}