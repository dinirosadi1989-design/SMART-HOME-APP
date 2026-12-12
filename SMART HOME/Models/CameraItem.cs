using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using SMART_HOME.Services;

namespace SMART_HOME.Models
{
    public class CameraItem : INotifyPropertyChanged
    {
        private string _name = "Kamera Baru";
        private string _sourceType = "Webcam Laptop / USB";
        private string _url = "http://192.168.1.15:8080";
        private string _webcamName = string.Empty;
        private bool _autoConnect = true;
        private bool _isStreaming = false;
        private ImageSource? _currentFrame;

        [JsonIgnore]
        private readonly UniversalCameraService _service = new();

        public event Action? StreamingStateChanged;

        public int Id { get; set; }

        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(); }
        }

        public string SourceType
        {
            get => _sourceType;
            set { _sourceType = value; OnPropertyChanged(); }
        }

        public string Url
        {
            get => _url;
            set { _url = value; OnPropertyChanged(); }
        }

        public string WebcamName
        {
            get => _webcamName;
            set { _webcamName = value; OnPropertyChanged(); }
        }

        public bool AutoConnect
        {
            get => _autoConnect;
            set { _autoConnect = value; OnPropertyChanged(); }
        }

        [JsonIgnore]
        public bool IsServiceRunning => _service.IsRunning;

        [JsonIgnore]
        public bool IsStreaming
        {
            get => _isStreaming;
            set
            {
                if (_isStreaming != value)
                {
                    _isStreaming = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StatusText));
                    StreamingStateChanged?.Invoke();
                }
            }
        }

        [JsonIgnore]
        public ImageSource? CurrentFrame
        {
            get => _currentFrame;
            set { _currentFrame = value; OnPropertyChanged(); }
        }

        [JsonIgnore]
        public string StatusText => IsStreaming ? "LIVE" : "OFF";

        public CameraItem()
        {
            _service.OnFrameReceived += frame =>
            {
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    CurrentFrame = frame;
                });
            };

            _service.OnConnectionChanged += connected =>
            {
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    IsStreaming = connected;
                    if (!connected)
                    {
                        CurrentFrame = null;
                    }
                });
            };
        }

        public async Task<bool> StartAsync()
        {
            if (SourceType == "Webcam Laptop / USB")
            {
                return await _service.StartWebcamAsync(WebcamName);
            }
            else
            {
                // Jangan paksa IsStreaming = true di sini! Biarkan OnConnectionChanged yang menyalakan jika gambar masuk
                await _service.StartUrlAsync(Url);
                return true;
            }
        }

        public async Task StopAsync()
        {
            await _service.StopAsync();
            IsStreaming = false;
            CurrentFrame = null;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}