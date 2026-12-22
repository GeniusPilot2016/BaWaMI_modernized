using System.Windows.Controls;

namespace Bawami;

public partial class ParamsSettings : UserControl
{
    public ParamsSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
