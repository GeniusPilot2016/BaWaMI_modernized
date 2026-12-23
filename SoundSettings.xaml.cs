using System.Windows.Controls;

namespace Bawami;

public partial class SoundSettings : UserControl
{
    public SoundSettings()
    {
        InitializeComponent();
        // Fit the sound-system labels without altering the actual audio settings.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
