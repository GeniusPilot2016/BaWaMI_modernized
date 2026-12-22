using System.Windows.Controls;

namespace Bawami;

public partial class OutputSettings : UserControl
{
    public OutputSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
