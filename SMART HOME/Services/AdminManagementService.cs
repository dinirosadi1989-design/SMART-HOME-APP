using System.IO;
using System.Text.Json;
using SMART_HOME.Models;

namespace SMART_HOME.Services
{
    public class AdminManagementService
    {
        private readonly string _filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "customers.json");
        private readonly string _updateInfoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update_info.json");

        // Ambil Data Pelanggan
        public List<CustomerItem> GetCustomers()
        {
            if (!File.Exists(_filePath)) return new List<CustomerItem>();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<CustomerItem>>(json) ?? new List<CustomerItem>();
        }

        // Simpan Data Pelanggan
        public void SaveCustomers(List<CustomerItem> customers)
        {
            var json = JsonSerializer.Serialize(customers, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }

        // Informasi Update Aplikasi untuk Pelanggan (Android / Web)
        public (string LatestVersion, string DownloadUrl, string Notes) GetLatestVersionInfo()
        {
            // Bisa dibaca dari file json update atau hardcode sementara
            return ("1.1.0", "https://yourserver.com/downloads/smarthome-latest.apk", "Perbaikan bug dan penambahan kontrol AC.");
        }
    }
}