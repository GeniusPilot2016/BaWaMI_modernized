using System.Windows.Controls;

namespace Bawami;

public partial class InputSettings : UserControl
{
    public InputSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
