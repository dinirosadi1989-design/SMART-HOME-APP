using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SMART_HOME.Models;

namespace SMART_HOME.Views
{
    public partial class CustomerManagementWindow : Window
    {
        public ObservableCollection<AdminCustomerProject> AllCustomers { get; set; } = new();
        private readonly string _dbPath = Path.Combine(AppContext.BaseDirectory, "customer_projects.json");
        private AdminCustomerProject? _selectedCustomer = null;

        public CustomerManagementWindow()
        {
            InitializeComponent();
            LoadData();
            ClearForm();
        }

        private void LoadData()
        {
            try
            {
                if (File.Exists(_dbPath))
                {
                    string json = File.ReadAllText(_dbPath);
                    var list = JsonSerializer.Deserialize<ObservableCollection<AdminCustomerProject>>(json);
                    AllCustomers = list ?? new ObservableCollection<AdminCustomerProject>();
                }
                else
                {
                    // TIDAK ADA DATA DUMMY LAGI. Database dimulai dalam keadaan kosong & murni input real.
                    AllCustomers = new ObservableCollection<AdminCustomerProject>();
                }

                DgCustomers.ItemsSource = AllCustomers;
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
                string json = JsonSerializer.Serialize(AllCustomers, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_dbPath, json);
                UpdateStatistics();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Gagal menyimpan data ke database: {ex.Message}", "Kesalahan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void UpdateStatistics()
        {
            TxtStatTotal.Text = AllCustomers.Count.ToString();
            TxtStatCompleted.Text = AllCustomers.Count(c => c.ProjectStatus == "Selesai & Aktif").ToString();
            TxtStatPending.Text = AllCustomers.Count(c => c.ProjectStatus != "Selesai & Aktif").ToString();
            TxtTotalCount.Text = $"{AllCustomers.Count} Pelanggan Terdaftar";

            // Tampilkan placeholder jika tabel kosong
            EmptyStatePanel.Visibility = AllCustomers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearForm()
        {
            _selectedCustomer = null;
            TxtProjectCode.Text = "PRJ-" + Guid.NewGuid().ToString("N")[..5].ToUpper();

            // Mengosongkan form input agar bersih siap diketik
            TxtName.Text = string.Empty;
            TxtPhone.Text = string.Empty;
            TxtEmail.Text = string.Empty;
            TxtAddress.Text = string.Empty;

            DpStartDate.SelectedDate = DateTime.Today;
            DpFinishDate.SelectedDate = DateTime.Today;

            CmbService.SelectedIndex = 0;
            TxtController.Text = "ESP32 8-Relay Module";
            TxtAppVersion.Text = "1.2.0";
            CmbStatus.SelectedIndex = 0;

            DgCustomers.SelectedItem = null;
        }

        private void BtnClearForm_Click(object sender, RoutedEventArgs e)
        {
            ClearForm();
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

            if (_selectedCustomer == null)
            {
                // Simpan Real Input Pelanggan Baru
                var newCust = new AdminCustomerProject
                {
                    ProjectCode = TxtProjectCode.Text,
                    CustomerName = TxtName.Text.Trim(),
                    PhoneNumber = TxtPhone.Text.Trim(),
                    Email = TxtEmail.Text.Trim(),
                    Address = TxtAddress.Text.Trim(),
                    StartDate = startDate,
                    FinishDate = finishDate,
                    ServiceType = ((ComboBoxItem)CmbService.SelectedItem)?.Content?.ToString() ?? "Smart Home IoT",
                    ControllerDevice = TxtController.Text.Trim(),
                    InstalledAppVersion = TxtAppVersion.Text.Trim(),
                    ProjectStatus = ((ComboBoxItem)CmbStatus.SelectedItem)?.Content?.ToString() ?? "Selesai & Aktif"
                };

                AllCustomers.Add(newCust);
                MessageBox.Show("Data pelanggan baru berhasil disimpan ke database!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                // Update Data Pelanggan yang Sedang Dipilih
                _selectedCustomer.CustomerName = TxtName.Text.Trim();
                _selectedCustomer.PhoneNumber = TxtPhone.Text.Trim();
                _selectedCustomer.Email = TxtEmail.Text.Trim();
                _selectedCustomer.Address = TxtAddress.Text.Trim();
                _selectedCustomer.StartDate = startDate;
                _selectedCustomer.FinishDate = finishDate;
                _selectedCustomer.ServiceType = ((ComboBoxItem)CmbService.SelectedItem)?.Content?.ToString() ?? _selectedCustomer.ServiceType;
                _selectedCustomer.ControllerDevice = TxtController.Text.Trim();
                _selectedCustomer.InstalledAppVersion = TxtAppVersion.Text.Trim();
                _selectedCustomer.ProjectStatus = ((ComboBoxItem)CmbStatus.SelectedItem)?.Content?.ToString() ?? _selectedCustomer.ProjectStatus;

                DgCustomers.Items.Refresh();
                MessageBox.Show("Data pelanggan berhasil diperbarui!", "Sukses", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            SaveData();
            ClearForm();
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCustomer == null)
            {
                MessageBox.Show("Pilih salah satu baris pelanggan di tabel terlebih dahulu!", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show($"Apakah Anda yakin ingin menghapus pelanggan '{_selectedCustomer.CustomerName}'?", "Konfirmasi Hapus", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
            {
                AllCustomers.Remove(_selectedCustomer);
                SaveData();
                ClearForm();
                MessageBox.Show("Data pelanggan telah dihapus dari database.", "Berhasil", MessageBoxButton.OK, MessageBoxImage.Information);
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
                if (item.Content.ToString() == text)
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
                var filtered = AllCustomers.Where(c =>
                    (c.CustomerName ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.PhoneNumber ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.Email ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    (c.ProjectCode ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase)
                ).ToList();

                DgCustomers.ItemsSource = filtered;
            }
        }
    }
}