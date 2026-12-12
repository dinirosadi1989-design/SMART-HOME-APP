using System.Windows;

namespace SMART_HOME.Views
{
    public partial class AllCctvWindow : Window
    {
        public AllCctvWindow()
        {
            InitializeComponent();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}