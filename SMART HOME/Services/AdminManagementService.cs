using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SMART_HOME.Models;

namespace SMART_HOME.Services
{
    public class AdminManagementService
    {
        private readonly string _filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "customers.json");
        private readonly string _appsDbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "customer_apps.json");

        public List<CustomerItem> GetCustomers()
        {
            if (!File.Exists(_filePath)) return new List<CustomerItem>();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<CustomerItem>>(json) ?? new List<CustomerItem>();
        }

        public void SaveCustomers(List<CustomerItem> customers)
        {
            var json = JsonSerializer.Serialize(customers, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }

        // Ambil Info Update Asli dari customer_apps.json (Tanpa Dummy)
        public (string LatestVersion, string DownloadUrl, string Notes) GetLatestVersionInfo()
        {
            try
            {
                if (File.Exists(_appsDbPath))
                {
                    var json = File.ReadAllText(_appsDbPath);
                    var list = JsonSerializer.Deserialize<List<CustomerAppDeployment>>(json);
                    var latest = list?
                        .Where(a => a.IsRunning)
                        .OrderByDescending(a => a.LastUpdateDate)
                        .FirstOrDefault();

                    if (latest != null)
                    {
                        return (latest.CurrentApkVersion, latest.ApkDownloadUrl, latest.ReleaseNotes);
                    }
                }
            }
            catch { }

            return (string.Empty, string.Empty, string.Empty);
        }
    }
}