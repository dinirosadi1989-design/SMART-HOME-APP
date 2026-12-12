using System;
using System.IO;
using System.Text.Json;
using SMART_HOME.Models;

namespace SMART_HOME.Services
{
    public class StorageService
    {
        private readonly string _filePath;

        public StorageService()
        {
            // File data otomatis disimpan di folder tempat aplikasi berjalan
            string baseFolder = AppDomain.CurrentDomain.BaseDirectory;
            _filePath = Path.Combine(baseFolder, "smarthome_data.json");
        }

        // Menyimpan data ke file JSON
        public void Save(SmartHomeData data)
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                string jsonString = JsonSerializer.Serialize(data, options);
                File.WriteAllText(_filePath, jsonString);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gagal menyimpan data: {ex.Message}");
            }
        }

        // Memuat data saat aplikasi dibuka kembali
        public SmartHomeData Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    string jsonString = File.ReadAllText(_filePath);
                    var data = JsonSerializer.Deserialize<SmartHomeData>(jsonString);
                    if (data != null) return data;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gagal memuat data: {ex.Message}");
            }

            // Jika belum ada file, kembalikan objek data baru
            return new SmartHomeData();
        }
    }
}