using System.Windows.Controls;

namespace Bawami;

public partial class ParamsSettings : UserControl
{
    public ParamsSettings()
    {
        InitializeComponent();
        // The parameter labels are shared with the original-style configuration layout.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
