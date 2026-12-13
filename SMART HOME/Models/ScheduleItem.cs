using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace SMART_HOME.Models
{
    public class ScheduleItem : INotifyPropertyChanged
    {
        private string _time = string.Empty;
        private string _title = string.Empty;
        private string _category = string.Empty;
        private bool _isActive = true;

        public string Time
        {
            get => _time;
            set { _time = value; OnPropertyChanged(); }
        }

        public string Title
        {
            get => _title;
            set
            {
                _title = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CardTheme));
                OnPropertyChanged(nameof(IconPathData));
            }
        }

        public string Category
        {
            get => _category;
            set
            {
                _category = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CardTheme));
                OnPropertyChanged(nameof(IconPathData));
            }
        }

        public bool IsActive
        {
            get => _isActive;
            set { _isActive = value; OnPropertyChanged(); }
        }

        [JsonIgnore]
        public string CardTheme
        {
            get
            {
                string key = $"{Category} {Title}".ToLower();
                if (key.Contains("ngaji") || key.Contains("belajar") || key.Contains("edukasi") || key.Contains("sholat"))
                    return "Purple";
                if (key.Contains("kerja") || key.Contains("kantor") || key.Contains("ayah") || key.Contains("ibu"))
                    return "Orange";
                if (key.Contains("aman") || key.Contains("kunci") || key.Contains("malam") || key.Contains("pintu"))
                    return "Teal";
                return "Blue";
            }
        }

        [JsonIgnore]
        public string IconPathData
        {
            get
            {
                string key = $"{Category} {Title}".ToLower();
                if (key.Contains("sholat") || key.Contains("malam") || key.Contains("aman") || key.Contains("kunci"))
                    return "M12.3 2a10 10 0 0 0-1.9 19.8 10 10 0 0 0 10.9-10.9A10.02 10.02 0 0 1 12.3 2z";
                if (key.Contains("sekolah"))
                    return "M12 3L1 9l4 2.18v6L12 21l7-3.82v-6l2-1.09V17h2V9L12 3zm6.82 6L12 12.72 5.18 9 12 5.28 18.82 9zM17 15.99l-5 2.73-5-2.73v-3.72L12 15l5-2.73v3.72z";
                if (key.Contains("ngaji") || key.Contains("belajar") || key.Contains("edukasi"))
                    return "M18 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zM6 4h5v8l-2.5-1.5L6 12V4z";
                if (key.Contains("kerja") || key.Contains("kantor"))
                    return "M20 6h-4V4c0-1.11-.89-2-2-2h-4c-1.11 0-2 .89-2 2v2H4c-1.11 0-1.99.89-1.99 2L2 19c0 1.11.89 2 2 2h16c1.1 0 2-.89 2-2V8c0-1.11-.89-2-2-2zm-6 0h-4V4h4v2z";

                return "M12 22c1.1 0 2-.9 2-2h-4c0 1.1.9 2 2 2zm6-6v-5c0-3.07-1.64-5.64-4.5-6.32V4c0-.83-.67-1.5-1.5-1.5s-1.5.67-1.5 1.5v.68C7.63 5.36 6 7.92 6 11v5l-2 2v1h16v-1l-2-2z";
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}