using System.Windows.Controls;

namespace Bawami;

public partial class SoundSettings : UserControl
{
    public SoundSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
