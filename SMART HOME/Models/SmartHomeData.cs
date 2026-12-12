using System.Collections.Generic;

namespace SMART_HOME.Models
{
    public class SmartHomeData
    {
        public int HouseCapacityWatt { get; set; } = 1300;
        public int AcTemp { get; set; } = 24;
        public bool IsDoorLocked { get; set; } = true;

        public string WhatsAppToken { get; set; } = string.Empty;
        public string WhatsAppTargetPhone { get; set; } = string.Empty;
        public bool IsWaNotificationEnabled { get; set; } = true;
        public string EmailReceiver { get; set; } = string.Empty;
        public string EmailSender { get; set; } = string.Empty;
        public string SelectedPort { get; set; } = "COM3";

        public List<DeviceItem> Devices { get; set; } = [];
        public List<LampItem> Lamps { get; set; } = [];
        public List<ScheduleItem> Schedules { get; set; } = [];
        public List<CameraItem> Cameras { get; set; } = []; // <-- DAFTAR KAMERA TERDAFTAR
    }
}