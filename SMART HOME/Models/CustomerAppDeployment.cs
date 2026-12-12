namespace SMART_HOME.Models
{
    public class CustomerAppDeployment
    {
        public string AppId { get; set; } = "APP-" + Guid.NewGuid().ToString("N")[..4].ToUpper();
        public string ProjectCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;

        // Custom Nama & Tagline Rumah per Pelanggan
        public string CustomAppTitle { get; set; } = "Dini's Home";
        public string CustomTagline { get; set; } = "Rumahku Surgaku";

        public string WebAppUrl { get; set; } = "http://localhost:5000";
        public string CurrentApkVersion { get; set; } = "1.2.0";
        public string ApkDownloadUrl { get; set; } = "http://localhost:5000/downloads/app.apk";
        public string ReleaseNotes { get; set; } = "Pembaruan kestabilan sistem.";
        public bool IsRunning { get; set; } = true;
        public DateTime LastUpdateDate { get; set; } = DateTime.Now;

        public string StatusDisplay => IsRunning ? "BERJALAN (ONLINE)" : "NONAKTIF";
        public string LastUpdateDisplay => LastUpdateDate.ToString("dd MMM yyyy HH:mm");
    }
}