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
    /// Interaction logic for HighPowerDevicesView.xaml
    /// </summary>
    public partial class HighPowerDevicesView : UserControl
    {
        public HighPowerDevicesView()
        {
            InitializeComponent();
        }

        private void BtnOpenAcRemote_Click(object sender, RoutedEventArgs e)
        {
            var remote = new SMART_HOME.Views.AcRemoteWindow(this.DataContext)
            {
                Owner = Window.GetWindow(this)
            };
            remote.ShowDialog();
        }
    }
}
