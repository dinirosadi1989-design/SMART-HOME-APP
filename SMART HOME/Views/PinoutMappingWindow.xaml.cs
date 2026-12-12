using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using SMART_HOME.Models;

namespace SMART_HOME.Views
{
    public partial class PinoutMappingWindow : Window
    {
        public ObservableCollection<PinMappingItem> PinList { get; set; } = new();

        // Property hasil yang akan diambil oleh Hardware Window
        public string CompiledPinoutString { get; private set; } = string.Empty;

        public PinoutMappingWindow(string currentPinoutText = "")
        {
            InitializeComponent();
            ParseInitialText(currentPinoutText);
            DgPinMapping.ItemsSource = PinList;
            UpdateCount();
            CmbPinSelect.SelectedIndex = 0;
        }

        private void ParseInitialText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            // Membaca baris demi baris jika sebelumnya sudah ada teks
            var lines = text.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                // Format: "GPIO 22 -> Relay 2 (Pompa Air)"
                if (line.Contains("->"))
                {
                    var parts = line.Split("->");
                    PinList.Add(new PinMappingItem
                    {
                        PinNumber = parts[0].Trim(),
                        ConnectedDevice = parts[1].Trim(),
                        PinMode = "Output (Relay)",
                        TriggerLevel = "Active LOW"
                    });
                }
                else
                {
                    PinList.Add(new PinMappingItem
                    {
                        PinNumber = "PIN",
                        ConnectedDevice = line.Trim(),
                        PinMode = "Digital",
                        TriggerLevel = "Active LOW"
                    });
                }
            }
        }

        private void UpdateCount()
        {
            TxtTotalPins.Text = $"{PinList.Count} Pin Terdaftar";
        }

        private void BtnAddPin_Click(object sender, RoutedEventArgs e)
        {
            string pin = CmbPinSelect.Text.Trim();
            // Ambil nama pin sebelum tanda kurung jika ada (misal: "GPIO 22 (Relay)" -> "GPIO 22")
            if (pin.Contains("(")) pin = pin.Split('(')[0].Trim();

            string device = TxtComponentName.Text.Trim();
            if (string.IsNullOrWhiteSpace(device))
            {
                MessageBox.Show("Nama komponen yang terhubung wajib diisi! (Contoh: Relay Pompa Air)", "Peringatan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string mode = ((ComboBoxItem)CmbPinMode.SelectedItem)?.Content?.ToString() ?? "Output";
            if (mode.Contains("(")) mode = mode.Split('(')[0].Trim();

            string trigger = ((ComboBoxItem)CmbTrigger.SelectedItem)?.Content?.ToString() ?? "Active LOW";
            if (trigger.Contains("(")) trigger = trigger.Split('(')[0].Trim();

            PinList.Add(new PinMappingItem
            {
                PinNumber = pin,
                ConnectedDevice = device,
                PinMode = mode,
                TriggerLevel = trigger,
                Notes = TxtNotes.Text.Trim()
            });

            UpdateCount();
            TxtComponentName.Text = string.Empty;
            TxtNotes.Text = string.Empty;
        }

        private void BtnDeletePin_Click(object sender, RoutedEventArgs e)
        {
            if (DgPinMapping.SelectedItem is PinMappingItem selected)
            {
                PinList.Remove(selected);
                UpdateCount();
            }
            else
            {
                MessageBox.Show("Pilih baris pin pada tabel yang ingin dihapus!", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void DgPinMapping_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgPinMapping.SelectedItem is PinMappingItem item)
            {
                TxtComponentName.Text = item.ConnectedDevice;
                TxtNotes.Text = item.Notes;
            }
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            // Kompilasi PinList menjadi teks berformat rapi:
            // "GPIO 22 -> Relay 2 (Pompa Air)"
            // "GPIO 4  -> Sensor DHT22"
            var sb = new StringBuilder();
            foreach (var item in PinList)
            {
                sb.AppendLine($"{item.PinNumber} -> {item.ConnectedDevice}");
            }

            CompiledPinoutString = sb.ToString().TrimEnd();
            DialogResult = true; // Menutup window dan memberi status OK
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}