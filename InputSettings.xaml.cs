using System.Windows.Controls;

namespace Bawami;

public partial class InputSettings : UserControl
{
    public InputSettings()
    {
        InitializeComponent();
        // The MIDI input labels use the same fitting routine as the other pages.
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }
}
