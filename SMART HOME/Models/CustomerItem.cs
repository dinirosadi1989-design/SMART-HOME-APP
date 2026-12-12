namespace SMART_HOME.Models
{
    public class CustomerItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; }
        public string Email { get; set; }
        public string DeviceLicenseKey { get; set; }
        public string AppVersion { get; set; }
        public bool IsActive { get; set; }
    }
}