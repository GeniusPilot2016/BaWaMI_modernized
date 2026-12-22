using System.Windows.Controls;

namespace Bawami;

public partial class ArduinoSettings : UserControl
{
    public ArduinoSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
