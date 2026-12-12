using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SMART_HOME.Views.Controls
{
    public partial class HeaderView : UserControl
    {
        private Storyboard _marqueeStoryboard;

        public HeaderView()
        {
            InitializeComponent();
            Loaded += (s, e) => StartMarquee();
            MarqueeCanvas.SizeChanged += (s, e) => StartMarquee();
            MarqueeTextBlock.SizeChanged += (s, e) => StartMarquee();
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