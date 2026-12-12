using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace SMART_HOME.Services
{
    public class WhatsAppService
    {
        private static readonly HttpClient _httpClient = new();

        public static async Task<bool> SendMessageAsync(string apiKey, string targetPhone, string message)
        {
            if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(targetPhone) || string.IsNullOrWhiteSpace(message))
                return false;

            try
            {
                // Membersihkan spasi dan menggabungkan banyak nomor dengan pemisah koma
                var cleanNumbers = targetPhone
                    .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(n => n.Trim())
                    .Where(n => !string.IsNullOrEmpty(n));

                string targetString = string.Join(",", cleanNumbers);

                if (string.IsNullOrEmpty(targetString)) return false;

                using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.fonnte.com/send");
                request.Headers.Add("Authorization", apiKey.Trim());

                var content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("target", targetString),
                    new KeyValuePair<string, string>("message", message),
                    new KeyValuePair<string, string>("countryCode", "62"),
                    new KeyValuePair<string, string>("delay", "2") // Jeda 2 detik agar pengiriman aman dan tidak terblokir
                });

                request.Content = content;
                var response = await _httpClient.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gagal kirim WA: {ex.Message}");
                return false;
            }
        }
    }
}