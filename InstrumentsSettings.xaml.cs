using System.Windows.Controls;

namespace Bawami;

public partial class InstrumentsSettings : UserControl
{
    public InstrumentsSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
