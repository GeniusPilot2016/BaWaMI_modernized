using System.Windows.Controls;

namespace Bawami;

public partial class ArduinoSettings : UserControl
{
    public ArduinoSettings()
    {
        InitializeComponent();
        // Allow for font and DPI changes when the original-sized motor page is displayed.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
