using System.Windows.Controls;

namespace Bawami;

public partial class SpeakerSettings : UserControl
{
    public SpeakerSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
