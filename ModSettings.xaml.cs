using System.Windows.Controls;

namespace Bawami;

public partial class ModSettings : UserControl
{
    public ModSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
