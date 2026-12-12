using Android.App;
using Android.Runtime;

namespace SMART_HOME.Mobile
{
    [Application(UsesCleartextTraffic = true)] // <-- Izinkan akses http:// IP lokal & Tailscale
    public class MainApplication : MauiApplication
    {
        public MainApplication(IntPtr handle, JniHandleOwnership ownership)
            : base(handle, ownership)
        {
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}