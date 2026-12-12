using System.Windows;
using System.Windows.Input;

namespace SMART_HOME.Views
{
    public partial class ArduinoSettingsWindow : Window
    {
        public ArduinoSettingsWindow()
        {
            InitializeComponent();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}