using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bawami.Engine;

namespace Bawami;

public partial class SpeakerSettings : UserControl
{
    readonly CancellationTokenSource lifetime = new();
    Func<bool>? active;
    Func<bool, bool>? change;
    bool busy;
    SpeakerCheck result = new(SpeakerState.ProbeError, "Checking PC speaker support…");

    public SpeakerSettings()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfigWindow.FitPage(this);
    }

    internal void Attach(Func<bool> isActive, bool selected, Func<bool,bool> apply)
    {
        active = isActive;
        change = apply;
        CheckUsePCSpeaker.IsChecked = selected;
        CheckUsePCSpeaker.Click += ToggleOutput;
        IsVisibleChanged += (_, _) => { if (IsVisible) _ = RefreshAsync(); };
        if (IsVisible) _ = RefreshAsync();
    }

    internal void StopChecks() => lifetime.Cancel();

    string displayText = "Checking PC speaker support…";
    bool displayWarning;
    string? displayDetail;

    internal void RefreshLanguage() => Display(displayText, displayWarning, displayDetail);

    void Display(string text, bool warning, string? detail = null)
    {
        displayText = text; displayWarning = warning; displayDetail = detail;
        DetectionPanel.Background = warning ? Brushes.LemonChiffon : Brushes.AliceBlue;
        DetectionText.Foreground = warning ? Brushes.DarkRed : Brushes.DarkSlateGray;
        DetectionText.Text = (warning ? Localization.T("Warning:") + " " : "") + Localization.T(text);
        SettingsHelp.SetDetail(DetectionText, detail);
        SettingsHelp.UpdateToolTip(DetectionText);
        Recheck.IsEnabled = !busy;
        Install.Visibility = result.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        Install.IsEnabled = !busy;
        // Always let the user return to sound-card output, even after a driver failure.
        CheckUsePCSpeaker.IsEnabled = !busy && (CheckUsePCSpeaker.IsChecked == true ||
            result.Ready || result.State == SpeakerState.NotDetected);
    }

    // This check may involve the driver and hardware. Keep the UI alive while waiting for the result.
    async Task RefreshAsync(bool install = false)
    {
        if (busy || active == null || lifetime.IsCancellationRequested) return;
        busy = true;
        Display(install ? "Installing PawnIO 2.2.0…" : "Checking PC speaker support…", false);
        bool installing = install;
        try
        {
            var token = lifetime.Token;
            if (!PawnIoStartup.Completion.IsCompleted)
            {
                Display("Checking PawnIO installation…", false);
                await PawnIoStartup.Completion.WaitAsync(token);
            }
            if (install)
            {
                bool restart = await Task.Run(() => PawnIoInstaller.InstallAsync(token), token);
                if (restart)
                {
                    result = new(SpeakerState.DriverUnavailable, "PawnIO installed. Restart Windows to finish setup.");
                    return;
                }
                installing = false;
            }
            bool playing = active();
            if (playing && result.State == SpeakerState.NotDetected) return;
            result = await Task.Run(() => SpeakerDetection.Check(playing), token);
            if (install && result.CanInstall)
                result = new(SpeakerState.DriverUnavailable, "Driver still unavailable. Restart Windows and recheck.");
        }
        catch (Win32Exception ex) when (installing && ex.NativeErrorCode == 1223)
        {
            result = new(SpeakerState.MissingDriver, "Installation cancelled. PawnIO is still required.");
        }
        catch (Exception ex)
        {
            result = installing
                ? new(SpeakerState.MissingDriver, "Installation failed. Hover for details or retry.", ex.Message)
                : new(SpeakerState.ProbeError, "Speaker check failed. Hover for details.", ex.Message);
        }
        finally
        {
            busy = false;
            if (!lifetime.IsCancellationRequested) Display(result.Message, !result.Ready, result.Detail);
        }
    }

    async void RecheckClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    async void InstallClick(object sender, RoutedEventArgs e)
    {
        if (result.CanInstall) await RefreshAsync(install: true);
    }

    async void ToggleOutput(object sender, RoutedEventArgs e)
    {
        bool enabled = CheckUsePCSpeaker.IsChecked == true;
        if (enabled && result.State == SpeakerState.NotDetected)
        {
            var answer = MessageBox.Show(Window.GetWindow(this),
                Localization.T("No PC speaker output detected. You may hear no sound.\n\nEnable “Use PC speaker” anyway?"),
                Localization.T("PC speaker output"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                CheckUsePCSpeaker.IsChecked = false;
                return;
            }
        }
        if (change == null || !change(enabled)) CheckUsePCSpeaker.IsChecked = !enabled;
        await RefreshAsync();
    }
}
