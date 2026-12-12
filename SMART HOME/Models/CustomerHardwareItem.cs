using System;
using System.Collections.ObjectModel;

namespace SMART_HOME.Models
{
    // Model Item untuk Price List Komponen
    public class HardwarePriceItem
    {
        public string ItemId { get; set; } = "PRC-" + Guid.NewGuid().ToString("N")[..4].ToUpper();
        public string ItemName { get; set; } = string.Empty;     // Contoh: Modul ESP32 DevKit V1
        public string Category { get; set; } = "Mikrokontroler";  // Mikrokontroler, Relay, Sensor, Power Supply, Kabel/Aksesoris
        public int Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; } = 0;              // Harga per unit (Rp)
        public decimal TotalPrice => Quantity * UnitPrice;

        public string UnitPriceFormatted => $"Rp {UnitPrice:N0}";
        public string TotalPriceFormatted => $"Rp {TotalPrice:N0}";
    }

    // Model Utama Hardware Pelanggan
    public class CustomerHardwareItem
    {
        public string HardwareId { get; set; } = "HW-" + Guid.NewGuid().ToString("N")[..5].ToUpper();
        public string ProjectCode { get; set; } = string.Empty;     // Relasi ke Pelanggan
        public string CustomerName { get; set; } = string.Empty;

        public string DeviceName { get; set; } = string.Empty;
        public string ControllerChip { get; set; } = "ESP32 DevKit V1";
        public string CommunicationType { get; set; } = "WiFi (MQTT Protocol)";
        public string IpAddress { get; set; } = "192.168.1.50";
        public string MqttTopic { get; set; } = "smarthome/client/relay";
        public string PinConfiguration { get; set; } = string.Empty; // Hasil generator form pinout

        public string WiringImagePath { get; set; } = string.Empty;  // Path file lokal diagram wiring
        public DateTime ConfigDate { get; set; } = DateTime.Today;
        public string ConfigDateDisplay => ConfigDate.ToString("dd MMM yyyy");

        // Daftar Price List Komponen untuk Hardware ini
        public ObservableCollection<HardwarePriceItem> PriceItems { get; set; } = new();

        public decimal TotalProjectCost
        {
            get
            {
                decimal sum = 0;
                foreach (var item in PriceItems) sum += item.TotalPrice;
                return sum;
            }
        }
        public string TotalProjectCostFormatted => $"Rp {TotalProjectCost:N0}";
    }
}