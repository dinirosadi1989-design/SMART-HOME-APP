using System;

namespace SMART_HOME.Models
{
    public class DistributionLogItem
    {
        public string LogId { get; set; } = "LOG-" + Guid.NewGuid().ToString("N")[..5].ToUpper();
        public string CustomerName { get; set; } = string.Empty;
        public string TargetDestination { get; set; } = string.Empty; // Nomor WA / Email
        public string Channel { get; set; } = "WhatsApp (Fonnte)";
        public string TokenUsed { get; set; } = string.Empty;        // Token Fonnte yang dipakai
        public string MessageContent { get; set; } = string.Empty;   // Isi lengkap pesan yang dikirim
        public string Status { get; set; } = "Terkirim";             // Terkirim / Gagal
        public string ResponseDetails { get; set; } = "OK";
        public DateTime Timestamp { get; set; } = DateTime.Now;

        public string TimestampDisplay => Timestamp.ToString("dd MMM yyyy HH:mm:ss");

        // Token sensor agar aman di tabel (contoh: abcd****1234)
        public string MaskedToken => string.IsNullOrWhiteSpace(TokenUsed)
            ? "(Default)"
            : (TokenUsed.Length > 8 ? $"{TokenUsed[..4]}****{TokenUsed[^4..]}" : "****");
    }
}