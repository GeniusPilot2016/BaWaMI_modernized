using System.Windows.Controls;

namespace Bawami;

public partial class OutputSettings : UserControl
{
    public OutputSettings()
    {
        InitializeComponent();
        // Fit the output-device page labels once the controls have been loaded.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
