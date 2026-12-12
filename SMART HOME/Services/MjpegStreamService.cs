using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace SMART_HOME.Services
{
    public class MjpegStreamService
    {
        private CancellationTokenSource? _cts;
        public event Action<BitmapImage>? OnFrameReceived;
        public bool IsRunning { get; private set; }

        public void Start(string url)
        {
            Stop();
            _cts = new CancellationTokenSource();
            IsRunning = true;
            Task.Run(() => StreamLoop(url, _cts.Token));
        }

        public void Stop()
        {
            IsRunning = false;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private async Task StreamLoop(string url, CancellationToken token)
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(8);

            // Sesuaikan URL stream bawaan aplikasi IP Webcam (/video)
            string streamUrl = url.TrimEnd('/');
            if (!streamUrl.EndsWith("/video"))
            {
                streamUrl += "/video";
            }

            while (!token.IsCancellationRequested && IsRunning)
            {
                try
                {
                    using var response = await client.GetAsync(streamUrl, HttpCompletionOption.ResponseHeadersRead, token);
                    using var stream = await response.Content.ReadAsStreamAsync(token);

                    var ms = new MemoryStream();
                    int b;
                    int prev = -1;

                    // Membaca frame JPEG dari multipart stream
                    while (!token.IsCancellationRequested && IsRunning && (b = stream.ReadByte()) != -1)
                    {
                        ms.WriteByte((byte)b);

                        // Deteksi penutup frame JPEG (0xFF, 0xD9)
                        if (prev == 0xFF && b == 0xD9)
                        {
                            byte[] frameBytes = ms.ToArray();
                            ms.SetLength(0);

                            // Deteksi pembuka frame JPEG (0xFF, 0xD8)
                            int startIndex = -1;
                            for (int i = 0; i < frameBytes.Length - 1; i++)
                            {
                                if (frameBytes[i] == 0xFF && frameBytes[i + 1] == 0xD8)
                                {
                                    startIndex = i;
                                    break;
                                }
                            }

                            if (startIndex >= 0)
                            {
                                int length = frameBytes.Length - startIndex;
                                var bmp = new BitmapImage();
                                using (var frameMs = new MemoryStream(frameBytes, startIndex, length))
                                {
                                    bmp.BeginInit();
                                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                                    bmp.StreamSource = frameMs;
                                    bmp.EndInit();
                                }
                                bmp.Freeze(); // Wajib agar BitmapImage aman dikirim antar thread ke UI

                                OnFrameReceived?.Invoke(bmp);
                            }
                        }
                        prev = b;
                    }
                }
                catch
                {
                    // Jika koneksi terputus, coba sambung ulang setiap 2 detik
                    await Task.Delay(2000, token);
                }
            }
        }
    }
}