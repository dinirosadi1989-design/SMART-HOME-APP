namespace SMART_HOME.Models
{
    public class PinMappingItem
    {
        public string PinNumber { get; set; } = "GPIO 22";     // Contoh: GPIO 22, D2, A0
        public string PinMode { get; set; } = "Output (Relay)"; // Output, Input Sensor, PWM, I2C
        public string ConnectedDevice { get; set; } = string.Empty; // Pompa Air, Lampu Depan, DHT22
        public string TriggerLevel { get; set; } = "Active LOW (Relay)"; // Active LOW / Active HIGH
        public string Notes { get; set; } = string.Empty;       // Keterangan tambahan

        public string DisplaySummary => $"{PinNumber} -> {ConnectedDevice} [{PinMode}]";
    }
}