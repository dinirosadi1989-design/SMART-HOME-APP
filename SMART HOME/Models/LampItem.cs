using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SMART_HOME.Models
{
    public class LampItem : INotifyPropertyChanged
    {
        private bool _isOn;
        private int _brightness = 100;

        public int DeviceId { get; set; } // Terhubung ke ID di AllDevices
        public string RoomName { get; set; } = string.Empty;
        public string LampName { get; set; } = string.Empty;
        public int Watt { get; set; }
        public string PinArduino { get; set; } = string.Empty;

        public bool IsOn
        {
            get => _isOn;
            set { _isOn = value; OnPropertyChanged(); }
        }

        public int Brightness
        {
            get => _brightness;
            set { _brightness = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}