using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SMART_HOME.Models;

namespace SMART_HOME.Views
{
    public partial class HardwareManagementWindow : Window
    {
        public ObservableCollection<CustomerHardwareItem> HardwareList { get; set; } = new();
        public ObservableCollection<CustomerLookupItem> CustomerLookup { get; set; } = new();
        public ObservableCollection<HardwarePriceItem> CurrentPriceItems { get; set; } = new();

        private readonly string _hwDbPath = Path.Combine(AppContext.BaseDirectory, "customer_hardware.json");
        private readonly string _customerDbPath = Path.Combine(AppContext.BaseDirectory, "customer_projects.json");
        private readonly string _wiringFolder = Path.Combine(AppContext.BaseDirectory, "WiringDiagrams");

        private CustomerHardwareItem? _selectedHardware = null;
        private string _uploadedImagePath = string.Empty;

        public HardwareManagementWindow()
        {
            InitializeComponent();

            if (!Directory.Exists(_wiringFolder))
                Directory.CreateDirectory(_wiringFolder);

            DgPriceItems.ItemsSource = CurrentPriceItems;

            LoadCustomersToCombo();
            LoadHardwareData();
            ClearForm();
        }

        public class CustomerLookupItem
        {
            public string ProjectCode { get; set; } = string.Empty;
            public string CustomerName { get; set; } = string.Empty;
            public string DisplayName => $"{CustomerName} ({ProjectCode})";
        }

        private void LoadCustomersToCombo()
        {
            CustomerLookup.Clear();
            if (File.Exists(_customerDbPath))
            {
                try
                {
                    string json = File.ReadAllText(_customerDbPath);
                    var customers = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    if (customers != null)
                    {
                        foreach (var c in customers)
                        {
                            CustomerLookup.Add(new CustomerLookupItem
                            {
                                ProjectCode = c.ProjectCode,
                                CustomerName = c.CustomerName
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

        // ==================== LOAD & SAVE REAL DATA (ZERO DUMMY) ====================
        private void LoadHardwareData()
        {
            try
            {
                if (File.Exists(_hwDbPath))
                {
                    string json = File.ReadAllText(_hwDbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<CustomerHardwareItem>>(json);
                    HardwareList = list ?? new ObservableCollection<CustomerHardwareItem>();
                }
                else
                {
                    // Mulai kosong murni real input
                    HardwareList = new ObservableCollection<CustomerHardwareItem>();
                }

                DgHardware.ItemsSource = HardwareList;
                UpdateCount();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal memuat data hardware: {ex.Message}", "Kesalahan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveHardwareData()
        {
            try
            {
                string json = JsonSerializer.Serialize(HardwareList, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_hwDbPath, json);
                UpdateCount();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal menyimpan data: {ex.Message}", "Kesalahan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void UpdateCount()
        {
            TxtHwCount.Text = $"{HardwareList.Count} Hardware Terdaftar";

            if (HardwareList.Count == 0)
            {
                EmptyHwState.Visibility = Visibility.Visible;
                DgHardware.Visibility = Visibility.Collapsed;

                TxtDetailPinout.Text = "Belum ada hardware yang dipilih.";
                ImgDetailWiring.Source = null;
                TxtNoDetailImage.Visibility = Visibility.Visible;
            }
            else
            {
                EmptyHwState.Visibility = Visibility.Collapsed;
                DgHardware.Visibility = Visibility.Visible;
            }
        }

        private void ClearForm()
        {
            _selectedHardware = null;
            _uploadedImagePath = string.Empty;
            TxtHwId.Text = "HW-" + Guid.NewGuid().ToString("N")[..5].ToUpper();
            TxtDeviceName.Text = string.Empty;
            TxtIpAddress.Text = "192.168.1.50";
            TxtMqttTopic.Text = "smarthome/client/relay";
            TxtPinMapping.Text = string.Empty;

            // Reset Tab Price List
            CurrentPriceItems.Clear();
            TxtPriceItemName.Text = string.Empty;
            TxtPriceQty.Text = "1";
            TxtPriceUnit.Text = "50000";
            CalculateTotalPrice();

            // Reset Tab Wiring
            ImgWiringPreview.Source = null;
            TxtNoImageNotice.Visibility = Visibility.Visible;

            DgHardware.SelectedItem = null;
        }

        private void BtnClearForm_Click(object sender, RoutedEventArgs e) => ClearForm();

        // ==================== LOGIKA PRICE LIST HARGA ====================
        private void BtnAddPriceItem_Click(object sender, RoutedEventArgs e)
        {
            string itemName = TxtPriceItemName.Text.Trim();
            if (string.IsNullOrWhiteSpace(itemName))
            {
                MessageBox.Show("Masukkan nama komponen terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(TxtPriceQty.Text, out int qty) || qty <= 0)
            {
                MessageBox.Show("Jumlah (Qty) harus berupa angka positif!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!decimal.TryParse(TxtPriceUnit.Text, out decimal unitPrice) || unitPrice < 0)
            {
                MessageBox.Show("Harga Satuan tidak valid!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string cat = ((ComboBoxItem)CmbItemCategory.SelectedItem)?.Content?.ToString() ?? "Komponen";

            CurrentPriceItems.Add(new HardwarePriceItem
            {
                ItemName = itemName,
                Category = cat,
                Quantity = qty,
                UnitPrice = unitPrice
            });

            TxtPriceItemName.Text = string.Empty;
            TxtPriceQty.Text = "1";
            CalculateTotalPrice();
        }

        private void CalculateTotalPrice()
        {
            decimal total = CurrentPriceItems.Sum(p => p.TotalPrice);
            TxtTotalProjectCost.Text = $"Rp {total:N0}";
        }

        // ==================== LOGIKA WIRING DIAGRAM ====================
        private void BtnUploadWiring_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "File Gambar Skematik (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
                Title = "Pilih Diagram Wiring Skematik"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    string ext = Path.GetExtension(dialog.FileName);
                    string destFileName = $"wiring_{TxtHwId.Text}_{Guid.NewGuid().ToString("N")[..4]}{ext}";
                    string destPath = Path.Combine(_wiringFolder, destFileName);

                    File.Copy(dialog.FileName, destPath, true);
                    _uploadedImagePath = destPath;

                    DisplayImagePreview(_uploadedImagePath, ImgWiringPreview, TxtNoImageNotice);
                    MessageBox.Show("Diagram wiring berhasil diunggah!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Gagal menyalin gambar: {ex.Message}");
                }
            }
        }

        private void DisplayImagePreview(string path, Image imgControl, TextBlock noticeBlock)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();

                imgControl.Source = bitmap;
                noticeBlock.Visibility = Visibility.Collapsed;
            }
            else
            {
                imgControl.Source = null;
                noticeBlock.Visibility = Visibility.Visible;
            }
        }

        private void BtnOpenFullImage_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_uploadedImagePath) && File.Exists(_uploadedImagePath))
            {
                Process.Start(new ProcessStartInfo(_uploadedImagePath) { UseShellExecute = true });
            }
            else
            {
                MessageBox.Show("Belum ada file gambar wiring yang diupload.", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ==================== PINOUT BUILDER MODAL ====================
        private void BtnOpenPinoutBuilder_Click(object sender, RoutedEventArgs e) => OpenPinoutDialog();
        private void TxtPinMapping_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenPinoutDialog();

        private void OpenPinoutDialog()
        {
            var pinoutWin = new PinoutMappingWindow(TxtPinMapping.Text);
            if (pinoutWin.ShowDialog() == true)
            {
                TxtPinMapping.Text = pinoutWin.CompiledPinoutString;
            }
        }

        // ==================== SIMPAN / HAPUS HARDWARE MASTER ====================
        private void BtnSaveHardware_Click(object sender, RoutedEventArgs e)
        {
            if (CmbCustomers.SelectedItem is not CustomerLookupItem selectedCust)
            {
                MessageBox.Show("Pilih pelanggan terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(TxtDeviceName.Text))
            {
                MessageBox.Show("Nama Alat / Modul wajib diisi!", "Validasi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string chip = ((ComboBoxItem)CmbControllerChip.SelectedItem)?.Content?.ToString() ?? "ESP32";
            string comm = ((ComboBoxItem)CmbCommType.SelectedItem)?.Content?.ToString() ?? "WiFi (MQTT)";

            if (_selectedHardware == null)
            {
                // Tambah Real Hardware Baru
                var hw = new CustomerHardwareItem
                {
                    HardwareId = TxtHwId.Text,
                    ProjectCode = selectedCust.ProjectCode,
                    CustomerName = selectedCust.CustomerName,
                    DeviceName = TxtDeviceName.Text.Trim(),
                    ControllerChip = chip,
                    CommunicationType = comm,
                    IpAddress = TxtIpAddress.Text.Trim(),
                    MqttTopic = TxtMqttTopic.Text.Trim(),
                    PinConfiguration = TxtPinMapping.Text.Trim(),
                    WiringImagePath = _uploadedImagePath,
                    ConfigDate = DateTime.Today,
                    PriceItems = new ObservableCollection<HardwarePriceItem>(CurrentPriceItems)
                };

                HardwareList.Add(hw);
                MessageBox.Show("Hardware dan Price List berhasil disimpan ke database!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                // Update Hardware yang Dipilih
                _selectedHardware.ProjectCode = selectedCust.ProjectCode;
                _selectedHardware.CustomerName = selectedCust.CustomerName;
                _selectedHardware.DeviceName = TxtDeviceName.Text.Trim();
                _selectedHardware.ControllerChip = chip;
                _selectedHardware.CommunicationType = comm;
                _selectedHardware.IpAddress = TxtIpAddress.Text.Trim();
                _selectedHardware.MqttTopic = TxtMqttTopic.Text.Trim();
                _selectedHardware.PinConfiguration = TxtPinMapping.Text.Trim();
                _selectedHardware.PriceItems = new ObservableCollection<HardwarePriceItem>(CurrentPriceItems);

                if (!string.IsNullOrEmpty(_uploadedImagePath))
                    _selectedHardware.WiringImagePath = _uploadedImagePath;

                DgHardware.Items.Refresh();
                MessageBox.Show("Konfigurasi hardware berhasil diperbarui!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            SaveHardwareData();
            ClearForm();
        }

        private void BtnDeleteHardware_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedHardware == null)
            {
                MessageBox.Show("Pilih hardware dari tabel terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show($"Apakah Anda yakin ingin menghapus hardware '{_selectedHardware.DeviceName}'?", "Konfirmasi Hapus", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                HardwareList.Remove(_selectedHardware);
                SaveHardwareData();
                ClearForm();
                MessageBox.Show("Data hardware berhasil dihapus.", "Informasi", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void DgHardware_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgHardware.SelectedItem is CustomerHardwareItem hw)
            {
                _selectedHardware = hw;
                TxtHwId.Text = hw.HardwareId;
                TxtDeviceName.Text = hw.DeviceName;
                TxtIpAddress.Text = hw.IpAddress;
                TxtMqttTopic.Text = hw.MqttTopic;
                TxtPinMapping.Text = hw.PinConfiguration;
                _uploadedImagePath = hw.WiringImagePath;

                // Sinkronkan Pelanggan
                var match = CustomerLookup.FirstOrDefault(c => c.ProjectCode == hw.ProjectCode);
                if (match != null) CmbCustomers.SelectedItem = match;

                SetComboByText(CmbControllerChip, hw.ControllerChip);
                SetComboByText(CmbCommType, hw.CommunicationType);

                // Sinkronkan Price List
                CurrentPriceItems.Clear();
                foreach (var item in hw.PriceItems) CurrentPriceItems.Add(item);
                CalculateTotalPrice();

                // Tampilkan Wiring Image
                DisplayImagePreview(hw.WiringImagePath, ImgWiringPreview, TxtNoImageNotice);

                // Tampilkan di Panel Bawah Kanan
                TxtDetailPinout.Text = $"[ALAT: {hw.DeviceName}]\n[CHIP: {hw.ControllerChip} | KOMUNIKASI: {hw.CommunicationType}]\n[IP: {hw.IpAddress} | MQTT: {hw.MqttTopic}]\n[TOTAL BIAYA: {hw.TotalProjectCostFormatted}]\n\n--- KONFIGURASI PINOUT GPIO ---\n{(string.IsNullOrWhiteSpace(hw.PinConfiguration) ? "(Belum disetting)" : hw.PinConfiguration)}";
                DisplayImagePreview(hw.WiringImagePath, ImgDetailWiring, TxtNoDetailImage);
            }
        }

        private static void SetComboByText(ComboBox cmb, string val)
        {
            foreach (ComboBoxItem item in cmb.Items)
            {
                if (item.Content.ToString() == val)
                {
                    cmb.SelectedItem = item;
                    break;
                }
            }
        }

        private void CmbCustomers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Opsional jika ingin melakukan autofilter saat dropdown pelanggan berubah
        }
    }
}