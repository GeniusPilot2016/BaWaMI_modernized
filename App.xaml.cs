using Bawami.Engine;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bawami;

public partial class App : Application
{
    readonly CancellationTokenSource lifetime = new();
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AttachConsole(uint processId);
    [DllImport("kernel32.dll")]
    static extern IntPtr GetConsoleWindow();
    const uint AttachParentProcess = 0xFFFFFFFF;

    static bool AttachParentConsole()
    {
        if (GetConsoleWindow() == IntPtr.Zero && !AttachConsole(AttachParentProcess)) return false;
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), Console.OutputEncoding) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), Console.OutputEncoding) { AutoFlush = true });
        return true;
    }

    private static void SkipEmptyToolTip(object sender, ToolTipEventArgs e)
    {
        // Read the current value on hover so bindings can supply text later.
        var value = ToolTipService.GetToolTip((DependencyObject)sender);
        var content = value is ToolTip tip ? tip.Content : value;
        if (content is null || (content is string text && string.IsNullOrWhiteSpace(text)))
            e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        lifetime.Cancel();
        lifetime.Dispose();
        base.OnExit(e);
    }

    // The command-line file writer and the normal GUI start from the same place.
    protected override async void OnStartup(StartupEventArgs e)
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement),
            ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(SkipEmptyToolTip));
        base.OnStartup(e);
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent,
            new KeyEventHandler((sender, key) => {
                if (key.Key != Key.F12 || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift)) return;
                key.Handled = true;
                if (sender is ExportWindow export) export.CancelRender();
                if (MainWindow is Bawami.MainWindow player) player.EmergencyStop();
            }), true);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool consoleRequested = e.Args.Any(a => a.Equals("/console", StringComparison.OrdinalIgnoreCase));
        bool hasConsole = consoleRequested || e.Args.Any(a => a.Equals("/stdmidi", StringComparison.OrdinalIgnoreCase))
            ? AttachParentConsole() : false;
        try
        {
            var settings = AppSettings.Load();
            Localization.SetLanguage(settings.Language);
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, ev) => { if (ReferenceEquals(sender, ev.OriginalSource)) Localization.Apply((Window)sender); }));
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), System.Windows.Controls.ContextMenu.OpenedEvent,
                new RoutedEventHandler((sender, _) => Localization.Apply((System.Windows.Controls.ContextMenu)sender)));
            var args = Rev134Arguments.Parse(e.Args, settings);
            args.ConsoleMode &= hasConsole;
            if (args.Destination != null)
            {
                var song = MidiSong.Load(args.FileName!, settings.Engine.Safety.StrictMidi, lifetime.Token);
                var synth = new Synth { Options = settings.Engine, Gain = settings.Gain };
                args.Apply(synth);
                await AudioExport.Render(song, synth, args.Destination, args.Quality, null, CancellationToken.None);
                if (!args.NoSave) settings.Save();
                Shutdown(0);
                return;
            }
            // Let normal audio playback start immediately. Physical speaker
            // playback needs the driver before its first output session.
            PawnIoStartup.Begin(lifetime.Token);
            if (args.Speaker || settings.Backend == 1) await PawnIoStartup.Completion;
            if (lifetime.IsCancellationRequested) return;
            var window = new MainWindow(settings, args);
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
            if ((args.Invisible || args.ConsoleMode) && args.FileName != null) window.Hide();
            string? notice = await PawnIoStartup.Completion;
            if (notice != null && window.IsVisible) window.ShowStartupStatus(notice);
        }
        catch (Exception error)
        {
            if (consoleRequested && hasConsole || e.Args.Any(a => a.Equals("/writewavonly", StringComparison.OrdinalIgnoreCase) || a.Equals("/writeoggonly", StringComparison.OrdinalIgnoreCase)))
                Console.Error.WriteLine(error.Message);
            else MessageBox.Show(error.Message, "BaWaMI", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}