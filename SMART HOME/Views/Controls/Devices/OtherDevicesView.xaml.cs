using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace SMART_HOME.Views.Controls.Devices
{
    /// <summary>
    /// Interaction logic for OtherDevicesView.xaml
    /// </summary>
    public partial class OtherDevicesView : UserControl
    {
        public OtherDevicesView()
        {
            InitializeComponent();
        }

        private void BtnOpenSecurityGate_Click(object sender, RoutedEventArgs e)
        {
            var win = new SMART_HOME.Views.SecurityGateWindow(this.DataContext)
            {
                Owner = Window.GetWindow(this)
            };
            win.ShowDialog();
        }
    }
}
