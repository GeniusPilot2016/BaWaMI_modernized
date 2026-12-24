using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using static Bawami.Localization;

namespace Bawami;

public partial class AiSettings : UserControl
{
    internal AiProvider Selected => (AiProvider)Services.SelectedItem;
    internal AiProvider? Saved { get; private set; }

    public AiSettings()
    {
        InitializeComponent();
        if (DesignerProperties.GetIsInDesignMode(this)) return;
        Services.ItemsSource = Enum.GetValues<AiProvider>();
        Services.SelectionChanged += (_,_) => RefreshProfile();
        Services.SelectedItem = AiProfiles.Preferred();
        IsVisibleChanged += (_,_) => { if (IsVisible) RefreshProfile(); else Secret.Clear(); };
    }

    internal void Choose(AiProvider provider) => Services.SelectedItem = provider;

    void RefreshProfile()
    {
        Secret.Clear();
        if (Services.SelectedItem is not AiProvider provider) return;
        bool ok = AiProfiles.TryRead(provider, out var data);
        Remove.IsEnabled = !ok || data.Key.Length > 0;
        SaveProfile.IsEnabled = ok;
        Status.Text = !ok ? T("Cannot decrypt this profile. Remove it to start over.") :
            data.Key.Length > 0 ? T("API key saved.") :
            T("No saved key. A key can also be provided through an environment variable.");
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!AiProfiles.TryRead(Selected, out var data)) { RefreshProfile(); return; }
        var key = Secret.Password.Trim();
        if (key.Any(char.IsWhiteSpace) || (key.Length == 0 && data.Key.Length == 0))
        {
            Status.Text = T("Check the API key.");
            return;
        }
        if (key.Length != 0) data.Key = key;
        try
        {
            AiProfiles.Save(Selected, data);
            Saved = Selected;
            RefreshProfile();
            if (data.Key.Length == 0) Status.Text = T("Saved.") + " " + Status.Text;
        }
        catch (Exception) { Status.Text = T("Could not update the encrypted file."); }
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(Window.GetWindow(this), T("Remove the saved key?") + " (" + Selected + ")",
            T("AI settings"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            if (AiProfiles.TryRead(Selected, out var data) && data.Model.Length > 0)
                AiProfiles.Save(Selected, new AiProfile { Model = data.Model });
            else AiProfiles.Remove(Selected);
            RefreshProfile();
        }
        catch (Exception) { Status.Text = T("Could not update the encrypted file."); }
    }
}
