using System.Windows.Controls;

namespace Bawami;

public partial class ModSettings : UserControl
{
    public ModSettings()
    {
        InitializeComponent();
        // Only fit the labels here; the configuration window deals with the moving waveform preview.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
