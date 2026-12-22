using System.Windows.Controls;

namespace Bawami;

public partial class InterfaceSettings : UserControl
{
    public InterfaceSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
