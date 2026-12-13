using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SMART_HOME.Views.Controls
{
    public partial class HeaderView : UserControl
    {
        private Storyboard _marqueeStoryboard;

        public HeaderView()
        {
            InitializeComponent();
            LoadAppVersionInfo(); // <-- Tambahkan baris ini

            Loaded += (s, e) => StartMarquee();
            MarqueeCanvas.SizeChanged += (s, e) => StartMarquee();
            MarqueeTextBlock.SizeChanged += (s, e) => StartMarquee();
        }

        private void LoadAppVersionInfo()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();

                // 1. Ambil versi aplikasi otomatis dari assembly
                var ver = assembly.GetName().Version;
                TxtAppVersion.Text = ver != null
                    ? $"v{ver.Major}.{ver.Minor}.{ver.Build}"
                    : "v1.0.0";

                // 2. Ambil waktu build/rilis otomatis (dikonversi ke jam lokal Indonesia)
                var buildMeta = assembly
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "BuildTimeUtc");

                DateTime updateTime;
                if (buildMeta != null && DateTime.TryParse(
                    buildMeta.Value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime utcTime))
                {
                    updateTime = utcTime.ToLocalTime();
                }
                else
                {
                    string exePath = Environment.ProcessPath ?? assembly.Location;
                    updateTime = File.Exists(exePath) ? File.GetLastWriteTime(exePath) : DateTime.Now;
                }

                TxtLastUpdated.Text = updateTime.ToString("dd MMM yyyy, HH:mm", new CultureInfo("id-ID"));
            }
            catch
            {
                TxtAppVersion.Text = "v1.0.0";
                TxtLastUpdated.Text = "-";
            }
        }

        private void StartMarquee()
        {
            if (MarqueeCanvas.ActualWidth <= 0 || MarqueeTextBlock.ActualWidth <= 0)
                return;

            if (_marqueeStoryboard != null)
                _marqueeStoryboard.Stop();

            double startX = MarqueeCanvas.ActualWidth;
            double endX = -MarqueeTextBlock.ActualWidth;
            double distance = startX - endX;

            // Atur kecepatan di sini (semakin besar angkanya, semakin cepat jalannya)
            double speedPixelsPerSecond = 85.0;
            double durationSeconds = distance / speedPixelsPerSecond;

            var animation = new DoubleAnimation
            {
                From = startX,
                To = endX,
                Duration = TimeSpan.FromSeconds(durationSeconds),
                RepeatBehavior = RepeatBehavior.Forever
            };

            _marqueeStoryboard = new Storyboard();
            Storyboard.SetTarget(animation, MarqueeTextBlock);
            Storyboard.SetTargetProperty(animation, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));
            _marqueeStoryboard.Children.Add(animation);
            _marqueeStoryboard.Begin();
        }

        private void MarqueeBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            if (_marqueeStoryboard != null)
                _marqueeStoryboard.Pause();
        }

        private void MarqueeBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_marqueeStoryboard != null)
                _marqueeStoryboard.Resume();
        }
    }
}