using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SMART_HOME.Models
{
    public class DeviceItem : INotifyPropertyChanged
    {
        private bool _isActive;
        private int _watt;
        private string _deviceName = string.Empty;
        private string _brand = string.Empty;
        private string _room = string.Empty;
        private string _category = "Lampu";

        public int Id { get; set; }
        public string IconSymbol { get; set; } = "💡";
        public string PinArduino { get; set; } = "Pin D2";

        public string Category
        {
            get => _category;
            set { _category = value; OnPropertyChanged(); }
        }

        public string DeviceName
        {
            get => _deviceName;
            set { _deviceName = value; OnPropertyChanged(); }
        }

        public string Brand
        {
            get => _brand;
            set { _brand = value; OnPropertyChanged(); }
        }

        public string Room
        {
            get => _room;
            set { _room = value; OnPropertyChanged(); }
        }

        public int Watt
        {
            get => _watt;
            set { _watt = value; OnPropertyChanged(); }
        }

        public bool IsActive
        {
            get => _isActive;
            set { _isActive = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}