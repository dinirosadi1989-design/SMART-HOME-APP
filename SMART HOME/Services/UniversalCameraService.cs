using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using FlashCap;

namespace SMART_HOME.Services
{
    public class UniversalCameraService
    {
        private CancellationTokenSource? _cts;
        private CaptureDevice? _webcamDevice;
        private bool _isConnected = false;

        public event Action<BitmapImage>? OnFrameReceived;
        public event Action<bool>? OnConnectionChanged;
        public bool IsRunning { get; private set; }

        private void SetConnected(bool status)
        {
            if (_isConnected != status)
            {
                _isConnected = status;
                OnConnectionChanged?.Invoke(status);
            }
        }

        public static List<string> GetAvailableWebcams()
        {
            var list = new List<string>();
            try
            {
                var devices = new CaptureDevices();
                foreach (var d in devices.EnumerateDescriptors())
                {
                    if (!string.IsNullOrWhiteSpace(d.Name))
                        list.Add(d.Name);
                }
            }
            catch { }
            return list;
        }

        // MODE 1: Webcam Laptop / USB
        public async Task<bool> StartWebcamAsync(string? webcamName)
        {
            await StopAsync();
            try
            {
                var devices = new CaptureDevices();
                var descriptors = devices.EnumerateDescriptors().ToList();
                if (!descriptors.Any())
                {
                    SetConnected(false);
                    return false;
                }

                var descriptor = descriptors.FirstOrDefault(d => d.Name == webcamName) ?? descriptors.First();
                var characteristic = descriptor.Characteristics
                    .Where(c => c.PixelFormat != PixelFormats.Unknown)
                    .OrderByDescending(c => c.PixelFormat == PixelFormats.JPEG)
                    .FirstOrDefault();

                if (characteristic == null)
                {
                    SetConnected(false);
                    return false;
                }

                IsRunning = true;
                _webcamDevice = await descriptor.OpenAsync(characteristic, OnWebcamBufferArrivedAsync);
                await _webcamDevice.StartAsync();
                return true;
            }
            catch
            {
                IsRunning = false;
                SetConnected(false);
                return false;
            }
        }

        private Task OnWebcamBufferArrivedAsync(PixelBufferScope bufferScope)
        {
            if (!IsRunning) return Task.CompletedTask;
            try
            {
                byte[] image = bufferScope.Buffer.ExtractImage();
                if (image != null && image.Length > 0)
                {
                    DecodeAndEmit(image, 0, image.Length);
                }
            }
            catch { }
            return Task.CompletedTask;
        }

        // MODE 2: Kamera HP / IP Camera (URL)
        public async Task StartUrlAsync(string rawUrl)
        {
            await StopAsync();
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                SetConnected(false);
                return;
            }

            _cts = new CancellationTokenSource();
            IsRunning = true;
            _ = Task.Run(() => UrlStreamLoop(rawUrl, _cts.Token));
        }

        public async Task StopAsync()
        {
            IsRunning = false;

            if (_cts != null)
            {
                _cts.Cancel();
                _cts.Dispose();
                _cts = null;
            }

            if (_webcamDevice != null)
            {
                try
                {
                    await _webcamDevice.StopAsync();
                    await _webcamDevice.DisposeAsync();
                }
                catch { }
                _webcamDevice = null;
            }

            SetConnected(false);
        }

        private async Task UrlStreamLoop(string rawUrl, CancellationToken token)
        {
            // Timeout singkat (4 detik) agar jika kamera HP mati, status langsung ketahuan OFF
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            string url = rawUrl.Trim();

            bool isSnapshot = url.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                              url.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                              url.EndsWith("/capture", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (!isSnapshot)
                {
                    var uri = new UriBuilder(url);
                    if (string.IsNullOrEmpty(uri.Path) || uri.Path == "/")
                        url = url.TrimEnd('/') + "/video";
                }
            }
            catch
            {
                SetConnected(false);
                return;
            }

            while (!token.IsCancellationRequested && IsRunning)
            {
                try
                {
                    if (isSnapshot)
                    {
                        byte[] bytes = await client.GetByteArrayAsync(url, token);
                        if (bytes.Length > 0)
                            DecodeAndEmit(bytes, 0, bytes.Length);
                        await Task.Delay(66, token);
                    }
                    else
                    {
                        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                        response.EnsureSuccessStatusCode();

                        using var stream = await response.Content.ReadAsStreamAsync(token);

                        var ms = new MemoryStream();
                        int b, prev = -1;

                        while (!token.IsCancellationRequested && IsRunning && (b = stream.ReadByte()) != -1)
                        {
                            ms.WriteByte((byte)b);

                            if (prev == 0xFF && b == 0xD9)
                            {
                                byte[] frameBytes = ms.ToArray();
                                ms.SetLength(0);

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
                                    DecodeAndEmit(frameBytes, startIndex, frameBytes.Length - startIndex);
                            }
                            prev = b;
                        }

                        // Jika stream berhenti tiba-tiba, tandai terputus (OFF)
                        SetConnected(false);
                    }
                }
                catch
                {
                    // Koneksi ditolak / HP Offline -> Status otomatis OFF!
                    SetConnected(false);
                    if (!token.IsCancellationRequested)
                        await Task.Delay(3000, token); // Coba sambung ulang otomatis tiap 3 detik
                }
            }
        }

        private void DecodeAndEmit(byte[] buffer, int offset, int count)
        {
            try
            {
                var bmp = new BitmapImage();
                using (var frameMs = new MemoryStream(buffer, offset, count))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = frameMs;
                    bmp.EndInit();
                }
                bmp.Freeze();

                // HANYA nyalakan status LIVE jika gambar video asli benar-benar berhasil di-decode!
                SetConnected(true);
                OnFrameReceived?.Invoke(bmp);
            }
            catch { }
        }
    }
}