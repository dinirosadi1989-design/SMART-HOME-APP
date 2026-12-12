using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace SMART_HOME
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Paksa WebBrowser WPF menggunakan Engine Edge/IE11 Modern
            SetWebBrowserEmulation();

            // Jalankan form admin Anda
            var window = new Views.AdminMasterView();
            window.Show();
        }

        private static void SetWebBrowserEmulation()
        {
            try
            {
                string appName = Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION");
                // 11001 (0x2AF9) = Internet Explorer 11 Edge Mode
                key.SetValue(appName, 11001, RegistryValueKind.DWord);
            }
            catch { }
        }
    }
}