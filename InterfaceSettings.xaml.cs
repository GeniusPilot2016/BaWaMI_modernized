using System.Windows.Controls;

namespace Bawami;

public partial class InterfaceSettings : UserControl
{
    public InterfaceSettings()
    {
        InitializeComponent();
        // Fit labels after loading, when their actual font sizes are known.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
