using System.Reflection;
using System.Windows;

namespace Bawami;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        if (System.ComponentModel.DesignerProperties.GetIsInDesignMode(this)) return;
        ControlTheme.SettingsCaption(this);
        // Get the version from the build itself so the About box need not be updated by hand each time.
        var assembly = typeof(AboutWindow).Assembly;
        var stage = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ReleaseStage")?.Value;
        VersionLabel.Text = Localization.T("Version") + ": " + ReleaseVersion.Format(assembly.GetName().Version!, stage);
    }
}
