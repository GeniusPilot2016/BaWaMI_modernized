using Bawami.Engine;
using Microsoft.Win32;
using NAudio.Midi;
using NAudio.Wave;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
namespace Bawami;

public partial class MainWindow : Window
{
    public Synth Synth { get; }
    internal readonly MotorOutput Motors = new();
    readonly Output output = new();
    DispatcherTimer timer = new(DispatcherPriority.Background);
    bool timerStarted;
    DateTime statusUntil;
    AppSettings settings;
    readonly Rev134Arguments launch;
    readonly int savedBackend;
    bool temporarySoundCard;
    CancellationTokenSource? exporting;
    CancellationTokenSource? seeking;
    double rendered;
    void SaveSettings()
    {
        if (!launch.NoSave) (settings with { Backend = (launch.Speaker || temporarySoundCard) ? savedBackend : settings.Backend }).Save();
    }
    MidiSong? song;
    MidiIn? midiIn;
    MidiOut? midiOut;
    bool ready, drag, updating, closed, hardware, outputReady;
    readonly object midiLock = new();
    readonly object logLock = new();
    long messageSequence;
    readonly Queue<MessageRow> log = new(4096);
    readonly MidiOutputQueue midiQueue;
    volatile bool captureMessages;
    ConfigWindow? config; MonitorWindow? monitor; MessagesWindow? messages; OverrideWindow? overrides; InstrumentWindow? library;
    static bool Designing => (bool)System.ComponentModel.DesignerProperties.IsInDesignModeProperty.GetMetadata(typeof(DependencyObject)).DefaultValue;
    public MainWindow() : this(Designing ? new AppSettings() : AppSettings.Load(), new Rev134Arguments()) { }
    internal MainWindow(AppSettings initial, Rev134Arguments args)
    {
        settings = initial;
        launch = args;
        savedBackend = settings.Backend;
        if (args.Speaker) settings.Backend = 1;
        if (Designing) { Synth = null!; midiQueue = null!; InitializeComponent(); return; }
        Synth = new Synth();
        InitializeComponent();
        midiQueue = new MidiOutputQueue((message, generation) => {
            lock (midiLock)
            {
                if (generation != midiQueue!.Generation) return;
                if (message.HasValue) SendMidiNow(message.Value); else MidiPanicNow();
            }
        });
        Player.ActionRequested += SurfaceAction; Synth.Loop = settings.Loop;
        Synth.MessagePlayed += m => { Log(m, "File"); if (settings.SendFile) SendMidi(m); }; Synth.PlaybackEnded += () => {
            if (Volatile.Read(ref midiOut) != null) midiQueue.Panic(false);
            if (launch.Invisible || launch.ConsoleMode) Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown(0)));
        };
        ready = true;
        try { ApplySettings(settings); }
        catch (Exception ex) when (settings.Backend == 1 && !outputReady)
        {
            // Preserve the saved speaker preference if setup was declined or
            // the hardware could not be opened on this run.
            temporarySoundCard = true;
            try
            {
                ApplySettings(settings with { Backend = 0 });
                Show(Localization.T("PC speaker unavailable. Using sound card. ").TrimEnd() + " " + ex.Message);
            }
            catch (Exception audioError) { Show(audioError.Message); }
        }
        catch (Exception ex) { Show(ex.Message); }
        timer.Tick += Tick; timer.Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(settings.Fps, 10, 60)); timer.Start(); timerStarted = true; Tick(null, EventArgs.Empty);
        if (args.FileName != null) Loaded += (_, _) => Load(args.FileName, args);
        else args.Apply(Synth);
        Closing += (_, e) => { if (exporting != null) { e.Cancel = true; exporting.Cancel(); } };
        Closed += (_, _) => { closed = true; loading?.Cancel(); seeking?.Cancel(); timer.Stop(); Motors.Dispose(); output.Dispose(); CloseInput(); midiQueue.Dispose(); CloseMidiOut(); try { settings.Loop = Synth.Loop; SaveSettings(); } catch { } };
    }
    // Native Windows 11 DWM attributes; 36 is TEXT, not the border.
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNativeWindowColors();
    }

    private void ApplyNativeWindowColors()
    {
        ApplyNativeWindowColors(settings.Skin == "Waveforms");
    }

    void ApplyNativeWindowColors(bool waveforms)
    {
        var handle = new WindowInteropHelper(this).Handle;
        int caption = waveforms ? 0x002F2A2B : 0x00550000; // COLORREF is 0x00BBGGRR.
        int text = 0x00FFFFFF;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref caption, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
    }
    void ApplyThemeColors(bool waveforms)
    {
        var bg = (System.Windows.Media.SolidColorBrush)FindResource("WaveBase");
        var gold = (System.Windows.Media.SolidColorBrush)FindResource("WaveText");
        var button = (System.Windows.Media.SolidColorBrush)FindResource("WavePlayerButtonFace");
        Background = waveforms ? bg : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 0, 85));
        TransportBar.Background = waveforms ? bg : System.Windows.Media.Brushes.Transparent;
        System.Windows.Documents.TextElement.SetForeground(TransportBar, waveforms ? gold : System.Windows.Media.Brushes.Cyan);
        foreach (var control in TransportBar.Children.OfType<Button>())
            control.Background = control.Tag?.ToString() == "config"
                ? (waveforms ? button : System.Windows.Media.Brushes.LimeGreen)
                : (waveforms ? button : (System.Windows.Media.Brush)FindResource("PlayerButtonFace"));
        LoopBox.Foreground = waveforms ? gold : System.Windows.Media.Brushes.Cyan;
        ApplyNativeWindowColors(waveforms);
    }

    void Show(string msg)
    {
        if (launch.ConsoleMode && launch.InfoLevel >= 1) try { Console.Out.WriteLine(Localization.T(msg)); } catch { }
        Player.Status = Localization.T(msg); statusUntil = DateTime.UtcNow.AddSeconds(6); UpdatePlayer();
    }
    internal void ShowStartupStatus(string message)
    {
        if (closed || exporting != null) return;
        if (temporarySoundCard && outputReady) Show(Localization.T("Using sound card. ").TrimEnd() + " " + Localization.T(message));
        else if (message != "PawnIO installed." || statusUntil < DateTime.UtcNow) Show(message);
    }
    public bool HardwareActive => hardware;
    // Only restart the output when the device or its timing parameters require it.
    public void ApplySettings(AppSettings s)
    {
        var previous = settings;
        bool restart = !outputReady || previous.Backend != s.Backend || previous.SoundDevice != s.SoundDevice || previous.Latency != s.Latency || previous.Buffers != s.Buffers || previous.Slice != s.Slice || previous.Cycle != s.Cycle || previous.Minimum != s.Minimum || previous.Cutoff != s.Cutoff || previous.MinWaveCycles != s.MinWaveCycles;
        if (restart)
        {
            outputReady = false; output.Stop(); Synth.Panic();
            try { StartOutput(s); }
            catch
            {
                if (!ReferenceEquals(previous, s)) try { StartOutput(previous); } catch { }
                throw;
            }
        }
        Synth.Options = s.Engine; Synth.Gain = s.Gain;
        if (previous.OutputDevice != s.OutputDevice || midiOut == null && s.OutputDevice != "Disabled")
        {
            CloseMidiOut(); try { for (int i = 0; i < MidiOut.NumberOfDevices; i++) if (MidiOut.DeviceInfo(i).ProductName == s.OutputDevice) { lock (midiLock) midiOut = new MidiOut(i); break; } }
            catch (Exception ex) { Show(Localization.T("MIDI output error: ").TrimEnd() + " " + ex.Message); }
        }
        if (previous.InputDevice != s.InputDevice || midiIn == null && s.InputDevice != "Disabled")
        {
            CloseInput(); try
            {
                for (int i = 0; i < MidiIn.NumberOfDevices; i++) if (MidiIn.DeviceInfo(i).ProductName == s.InputDevice)
                {
                    midiIn = new MidiIn(i); midiIn.MessageReceived += (_, a) => {
                        int m = a.RawMessage, status = m & 255, velocity = (m >> 16) & 127; var cfg = settings;
                        if (cfg.CustomMap && status >= 0x80 && status < 0xf0 && cfg.ChannelMap.Length == 16) status = (status & 0xf0) | Math.Clamp(cfg.ChannelMap[status & 15], 0, 15);
                        if (cfg.CustomVelocity && (status & 0xf0) == 0x90 && velocity > 0) velocity = Math.Clamp((int)Math.Round(127 * Math.Pow(velocity / 127.0, Math.Pow(4, 1 - 2 * cfg.VelocityCurve))), 1, 127);
                        var msg = new Engine.MidiMessage(Synth.Position, status, (m >> 8) & 127, velocity);
                        Synth.Live(msg.Status, msg.A, msg.B); Log(msg, "Live"); if (cfg.EchoInput) SendMidi(msg);
                    }; midiIn.SysexMessageReceived += (_, a) => {
                        var bytes = a.SysexBytes; Synth.LiveSystem(bytes); var msg = new Engine.MidiMessage(Synth.Position, 0xf0, 0, 0, bytes); Log(msg, "Live"); if (settings.EchoInput) SendMidi(msg);
                    }; midiIn.CreateSysexBuffers(4, 4096); midiIn.Start(); break;
                }
            }
            catch (Exception ex) { CloseInput(); Show(Localization.T("MIDI input error: ").TrimEnd() + " " + ex.Message); }
        }
        if (s.Backend == 1 && hardware) temporarySoundCard = false;
        s.Loop = Synth.Loop; settings = s; Motors.Config = s.Motors;
        ClassicSurface.SelectSkin(s.Skin);
        ApplyThemeColors(s.Skin == "Waveforms");
        SeekBackground.Source = ClassicSurface.Asset("posback.bmp", true);
        SeekForeground.Source = ClassicSurface.Asset("posfront.bmp", true);
        Player.InvalidateVisual();
        if (previous.Engine.Safety.Workplace != s.Engine.Safety.Workplace ||
           previous.Engine.Safety.FilterText != s.Engine.Safety.FilterText ||
           previous.Engine.Safety.HideLyrics != s.Engine.Safety.HideLyrics ||
           previous.Engine.Safety.HideGraphics != s.Engine.Safety.HideGraphics)
        {
            ClearLog();
            Player.LcdText = ""; Player.LcdGraphic = null;
        }
        if (!settings.CpuWarning) { output.ResetLoadMeter(); Player.CpuLow = false; }
        if (previous.PreferFps != s.PreferFps || !timerStarted && s.PreferFps)
        {
            timer.Stop(); timer.Tick -= Tick; timer = new DispatcherTimer(s.PreferFps ? DispatcherPriority.Render : DispatcherPriority.Background);
            if (timerStarted) { timer.Tick += Tick; timer.Start(); }
        }
        timer.Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(s.Fps, 10, 60));
        SaveSettings();
    }
    void StartOutput(AppSettings s)
    {
        hardware = false;
        if (s.Backend == 1)
        {
            output.Hardware(Synth, s.Slice, s.Minimum, s.Cutoff, e => Dispatcher.BeginInvoke(new Action(() => { if (closed) return; outputReady = false; hardware = false; EmergencyStop(); Show(e.Message); })), s.Cycle, s.MinWaveCycles, launch.PitDump); hardware = true;
        }
        else if (launch.Silent)
        {
            output.Silent(Synth);
        }
        else
        {
            int device = -1; for (int i = 0; i < WaveOut.DeviceCount; i++) if (WaveOut.GetCapabilities(i).ProductName == s.SoundDevice) { device = i; break; }
            output.SoundCard(Synth, device, s.Latency, s.Buffers, e => Dispatcher.BeginInvoke(new Action(() => { if (closed) return; outputReady = false; EmergencyStop(); Show(Localization.T("Audio output: ").TrimEnd() + " " + e.Message); })));
        }
        outputReady = true;
    }
    void StartPlayback()
    {
        if (settings.ResetAtStart && Synth.Position < .001)
        {
            byte[][] resets = { new byte[] { 0xf0, 0x7e, 0x7f, 0x09, 0x01, 0xf7 }, new byte[] { 0xf0, 0x7e, 0x7f, 0x09, 0x03, 0xf7 }, new byte[] { 0xf0, 0x41, 0x10, 0x42, 0x12, 0x40, 0, 0x7f, 0, 0x41, 0xf7 }, new byte[] { 0xf0, 0x43, 0x10, 0x4c, 0, 0, 0x7e, 0, 0xf7 } };
            var bytes = resets[Math.Clamp(settings.ResetType, 0, 3)]; SendMidi(new Engine.MidiMessage(0, 0xf0, 0, 0, bytes), true);
        }
        Synth.Play();
    }
    public void ResetMidi() { loading?.Cancel(); seeking?.Cancel(); Synth.Stop(); ClearCpuWarning(); MidiPanic(); Show("All notes off; transport reset."); }
    void ClearCpuWarning() { output.ResetLoadMeter(); Player.CpuLow = false; UpdatePlayer(); }
    void ApplyChannels(int ch, Action<int> action) { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { for (int i = 0; i < 16; i++) action(i); } else action(ch); }
    void ToggleMute(int ch) { bool muted = !Synth.Snapshot()[ch].Muted; ApplyChannels(ch, i => Synth.Mute(i, muted)); }
    void ToggleDrum(int ch)
    {
        bool drummer = !Synth.Snapshot(false)[ch].Drum;
        ApplyChannels(ch, i => {
            var p = Synth.CurrentInstrument(i);
            Synth.SetOverride(i, Synth.Overrides()[i] with { Drum = drummer, Program = p.Program, Msb = p.Msb, Lsb = p.Lsb });
        });
    }
    void ChangeControl(int ch, string key, int value)
    {
        value = Math.Clamp(value, 0, 127); ApplyChannels(ch, i => { var old = Synth.Overrides()[i]; Synth.SetOverride(i, key switch { "volume" => old with { Volume = value }, "expression" => old with { Expression = value }, "pan" => old with { Pan = value }, _ => old }); });
    }
    void PickInstrument(int ch)
    {
        var d = new InstrumentWindow(this, Synth, true); if (d.ShowDialog() == true && d.Selected != null)
        {
            var choice = d.Selected; ApplyChannels(ch, i => { var old = Synth.Overrides()[i]; Synth.SetOverride(i, old with { Program = choice.Program, Msb = choice.Msb, Lsb = choice.Lsb, Drum = false }); });
        }
    }
    void Open_Click(object s, RoutedEventArgs e) => OpenFile();
    void OpenFile() { var d = new OpenFileDialog { Filter = Localization.T("MIDI files") + " (*.mid;*.midi)|*.mid;*.midi|" + Localization.T("All files") + "|*.*" }; if (d.ShowDialog() == true) Load(d.FileName); }
    void OnDrop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0) Load(paths[0]); }
    CancellationTokenSource? loading;
    // One command for stopping playback, pending work and the other connected outputs.
    internal void EmergencyStop()
    {
        exporting?.Cancel();
        Motors.Disconnect();
        ResetMidi();
        try { CloseInput(); } catch (Exception error) { Show(Localization.T("MIDI input: ").TrimEnd() + " " + error.Message); return; }
        Show("Emergency stop. Live input and motor output disconnected.");
    }

    // Loading a large MIDI on the GUI thread makes the window look rather dead. Do the parsing elsewhere.
    async void Load(string path, Rev134Arguments? args = null)
    {
        if (exporting != null) return;
        loading?.Cancel();
        using var request = new CancellationTokenSource();
        loading = request;
        bool strict = settings.Engine.Safety.StrictMidi;
        try
        {
            var loaded = await Task.Run(() => MidiSong.Load(path, strict, request.Token), request.Token);
            if (closed || request.IsCancellationRequested || exporting != null) return;
            InstallSong(loaded, args, null);
        }
        catch (Exception ex)
        {
            if (!closed && !request.IsCancellationRequested)
            {
                if (launch.ConsoleMode || launch.Invisible)
                {
                    if (launch.ConsoleMode) try { Console.Error.WriteLine(ex.Message); } catch { }
                    Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown(1)));
                }
                else Show(ex.Message);
            }
        }
        finally { if (loading == request) loading = null; }
    }
    byte[]? generatedMidi;

    internal void RefreshSongTitle()
    {
        if (generatedMidi != null)
            Title = Localization.T("BaWaMI - AI Generated Music");
        else if (song != null)
            Title = $"BaWaMI - {song.Name}";
    }

    void InstallSong(MidiSong loaded, Rev134Arguments? args, byte[]? generated)
    {
        double start = args?.StartTime(loaded) ?? 0;
        seeking?.Cancel();
        MidiPanic();
        song = loaded;
        if (settings.ClearOverrides) Synth.ClearOverrides();
        if (settings.ClearMute) Synth.ClearMute();
        Synth.Load(song);
        if (start > 0) Synth.Seek(start);
        args?.Apply(Synth);
        ClearCpuWarning();
        ClearLog();
        generatedMidi = generated;
        RefreshSongTitle();
        if (outputReady)
        {
            Player.Status = "";
            if ((args?.PlayNow ?? (settings.AutoPlay ? 1 : 0)) > 0) StartPlayback();
        }
    }

    void OpenMusicMaker()
    {
        if (closed || exporting != null || loading != null) return;
        var dialog = new AiMusicWindow { Owner = this, Strict = settings.Engine.Safety.StrictMidi };
        if (dialog.ShowDialog() != true || closed || dialog.Song == null || dialog.Midi == null) return;
        try { InstallSong(dialog.Song, null, dialog.Midi); }
        catch (Exception error) { Show(error.Message); }
    }

    void SaveGeneratedMidi()
    {
        if (generatedMidi is not { } bytes) return;
        string suggestedName = song is null ? "AI Generated Music.mid" : Path.GetFileName(song.Name);
        var dialog = new SaveFileDialog
        {
            FileName = suggestedName,
            DefaultExt = ".mid",
            Filter = Localization.T("MIDI files") + " (*.mid)|*.mid",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllBytes(dialog.FileName, bytes); }
        catch (Exception error) { Show(error.Message); }
    }

    void Exit_Click(object s, RoutedEventArgs e) => Close();
    void Rewind_Click(object s, RoutedEventArgs e) { Seek(0); }
    void Play_Click(object s, RoutedEventArgs e) => PlayPause();
    void PlayPause() { if (Synth.Playing) { Synth.Pause(); ClearCpuWarning(); MidiPanic(); } else if (song == null) Show("Open a MIDI file first."); else if (!outputReady) Show("Select a working output in Configuration."); else StartPlayback(); }
    void Stop_Click(object s, RoutedEventArgs e) => ResetMidi();
    void Panic_Click(object s, RoutedEventArgs e) { Synth.Panic(); MidiPanic(); Show("All notes off."); }
    async void Seek(double pos)
    {
        if (song == null || loading != null) return;
        seeking?.Cancel();
        using var request = new CancellationTokenSource();
        seeking = request;
        MidiPanic();
        try
        {
            await Task.Run(() => Synth.Seek(pos, request.Token), request.Token);
            if (!closed && ReferenceEquals(seeking, request)) ClearCpuWarning();
        }
        catch (OperationCanceledException) { }
        finally { if (ReferenceEquals(seeking, request)) seeking = null; }
    }
    // This is the display timer. Actual MIDI timing comes from the output/synth clock.
    void Tick(object? sender, EventArgs e)
    {
        if (closed) return;
        if (exporting != null)
        {
            Player.Position = rendered * Player.Duration;
            Player.Progress = rendered;
            UpdatePlayer();
            return;
        }
        int fps = Math.Clamp(settings.Fps, 10, 60);
        if (settings.Engine.Safety.AdaptiveDisplay && !hardware && output.SoundThreadOverloaded)
            fps = Math.Min(12, fps);
        var refresh = TimeSpan.FromMilliseconds(1000.0 / fps);
        if (timer.Interval != refresh) timer.Interval = refresh;
        // Rev134 measured the sound thread; GUI delays, modal dialogs and
        // the system's total CPU usage must never generate this graphic.
        if (!Synth.TryReadDisplay(() => {
            Player.CpuLow = settings.CpuWarning && outputReady && !hardware && Synth.HasPlaybackActivity && output.SoundThreadOverloaded;
            Player.Channels = Synth.Snapshot(settings.DisplayMode == 2 && !hardware); Player.Stabilize = settings.Stabilize; Player.Mode = settings.DisplayMode; Player.Hardware = hardware; Player.Position = Synth.DisplayTime; Player.Duration = Synth.Duration;
            Player.Progress = Synth.Progress; Player.Playing = Synth.Playing; Player.Loop = Synth.Loop; var voiceUse = Synth.VoiceUsage(); Player.HeldVoices = voiceUse.Held; Player.ReleasingVoices = voiceUse.Releasing; Player.PercussionVoices = voiceUse.Percussion; Player.VoiceLimit = Synth.Options.Polyphony;
            var lcd = Synth.Lcd(); Player.LcdText = settings.ShowScope ? lcd.Item1 : ""; Player.LcdGraphic = settings.ShowScope ? lcd.Item2 : null;
        })) return;
        if (statusUntil < DateTime.UtcNow) Player.Status = ""; UpdatePlayer();
    }
    void UpdatePlayer()
    {
        Player.InvalidateVisual();
        StatusText.Text = Player.Status;
        TimeText.Text = TimeSpan.FromSeconds(Math.Max(0, Player.Position)).ToString(@"mm\:ss\.ff").Replace('.', ',');
        PercentText.Text = $"{Player.Progress * 100:F2}%".Replace('.', ',');
        LoopBox.IsChecked = Player.Loop;
        double fraction = Player.Duration > 0 ? Math.Clamp(Player.Position / Player.Duration, 0, 1) : 1;
        FillClip.Rect = new Rect(0, 0, (SeekBar.ActualWidth > 0 ? SeekBar.ActualWidth : 354) * fraction, SeekBar.ActualHeight > 0 ? SeekBar.ActualHeight : 27);
        RewindIcon.IsEnabled = Player.Duration > 0;
        PlayIcon.IsEnabled = Player.Duration > 0 && !Player.Playing;
        StopIcon.IsEnabled = Player.Playing;
    }

    void TransportClick(object sender, RoutedEventArgs e)
    {
        var action = (string)((FrameworkElement)sender).Tag;
        FlashButton(action);
        SurfaceAction(action, -1, 0);
        LoopBox.IsChecked = Synth.Loop;
    }

    void FlashButton(string action)
    {
        foreach (var button in TransportBar.Children.OfType<Button>())
            if (Equals(button.Tag, action))
                button.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.72, 1, TimeSpan.FromMilliseconds(115))
                { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
    }

    void TransportMenu(object sender, MouseButtonEventArgs e) => SurfaceAction("menu", -1, 0);
    void BeginSeek(object sender, MouseButtonEventArgs e) => SeekBar.CaptureMouse();
    void EndSeek(object sender, MouseButtonEventArgs e)
    {
        if (!SeekBar.IsMouseCaptured) return;
        SeekBar.ReleaseMouseCapture();
        SurfaceAction("seek", -1, Math.Clamp(e.GetPosition(SeekBar).X / Math.Max(1, SeekBar.ActualWidth), 0, 1));
    }

    void SurfaceAction(string action, int ch, double value)
    {
        if (exporting != null) { if (action == "stop") exporting.Cancel(); return; }
        switch (action)
        {
            case "open": OpenFile(); break;
            case "config": OpenConfig(); break;
            case "play": PlayPause(); break;
            case "stop": ResetMidi(); break;
            case "rewind": Seek(0); break;
            case "loop": Synth.Loop = !Synth.Loop; settings.Loop = Synth.Loop; break;
            case "seek": Seek(Synth.Duration * value); break;
            case "mute": ToggleMute(ch); break;
            case "volume": case "expression": case "pan": ChangeControl(ch, action, (int)Math.Round(value)); break;
            case "unlockvolume":
            case "unlockexpression":
            case "unlockpan":
                ApplyChannels(ch, i => { var o = Synth.Overrides()[i]; Synth.SetOverride(i, action == "unlockvolume" ? o with { Volume = null } : action == "unlockexpression" ? o with { Expression = null } : o with { Pan = null }); }); break;
            case "instrument": InstrumentMenu(ch); break;
            case "channelmenu": ChannelMenu(ch); break;
            case "menu": GeneralMenu(); break;
        }
    }
    static MenuItem Menu(string label, Action action, bool? check = null)
    {
        var item = new MenuItem { Header = Localization.T(label) }; if (check.HasValue) { item.IsCheckable = true; item.IsChecked = check.Value; }
        item.Click += (_, _) => action(); return item;
    }
    void OpenMenu(ContextMenu menu) { Localization.Apply(menu); ControlTheme.StyleMenu(menu); menu.PlacementTarget = Player; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; menu.IsOpen = true; }
    void SetInstrument(int ch, InstrumentChoice choice) { ApplyChannels(ch, i => { var old = Synth.Overrides()[i]; Synth.SetOverride(i, old with { Program = choice.Program, Msb = choice.Msb, Lsb = choice.Lsb, Drum = false }); }); }
    void InstrumentMenu(int ch)
    {
        var state = Synth.Snapshot()[ch]; var menu = new ContextMenu();
        menu.Items.Add(Menu("Lock instrument", () => {
            if (state.Override.Program.HasValue) ApplyChannels(ch, i => { var o = Synth.Overrides()[i]; Synth.SetOverride(i, o with { Program = null, Msb = null, Lsb = null, Drum = null }); });
            else ApplyChannels(ch, i => {
                var p = Synth.CurrentInstrument(i);
                Synth.SetOverride(i, Synth.Overrides()[i] with { Program = p.Program, Msb = p.Msb, Lsb = p.Lsb });
            });
        }, state.Override.Program.HasValue));
        menu.Items.Add(Menu("Percussion mode", () => ToggleDrum(ch), state.Drum)); menu.Items.Add(new Separator());
        var groups = new[] { "Piano", "Chromatic Percussion", "Organ", "Guitar", "Bass", "Strings", "Ensemble", "Brass", "Reed", "Pipe", "Synth Lead", "Synth Pad", "Synth Effects", "Ethnic", "Percussive", "Sound Effects" };
        var choices = Synth.Instruments();
        for (int g = 0; g < 16; g++)
        {
            var group = new MenuItem { Header = $"{g * 8,3}  →  {g * 8 + 7,3}       {Localization.T(groups[g])}" };
            foreach (var c in choices.Where(v => v.Program / 8 == g && v.Msb == 0 && v.Lsb == 0))
            {
                var item = Menu($"[{c.Program:D3}]  {Localization.T(c.Name)}", () => SetInstrument(ch, c)); var variants = choices.Where(v => v.Program == c.Program && (v.Msb != 0 || v.Lsb != 0)).ToArray();
                if (variants.Length > 0) { item.Items.Add(Menu("Default", () => SetInstrument(ch, c))); foreach (var variation in variants) item.Items.Add(Menu($"[H{variation.Msb:D3}.L{variation.Lsb:D3}] {Localization.T(variation.Name)}", () => SetInstrument(ch, variation))); }
                group.Items.Add(item);
            }
            menu.Items.Add(group);
        }
        OpenMenu(menu);
    }
    void ChannelMenu(int ch)
    {
        var states = Synth.Snapshot(false); var c = states[ch]; var menu = new ContextMenu(); menu.Items.Add(Menu("Unmuted (new notes can start)", () => ToggleMute(ch), !c.Muted)); menu.Items.Add(Menu("Override instrument…", () => InstrumentMenu(ch)));
        menu.Items.Add(Menu("Override volume", () => ApplyChannels(ch, i => { var o = Synth.Overrides()[i]; Synth.SetOverride(i, o with { Volume = c.Override.Volume.HasValue ? null : states[i].Volume }); }), c.Override.Volume.HasValue));
        menu.Items.Add(Menu("Override expression", () => ApplyChannels(ch, i => { var o = Synth.Overrides()[i]; Synth.SetOverride(i, o with { Expression = c.Override.Expression.HasValue ? null : states[i].Expression }); }), c.Override.Expression.HasValue));
        menu.Items.Add(Menu("Override other controls…", () => OpenOverrides(ch))); menu.Items.Add(MotorMenu(ch)); menu.Items.Add(Menu("Clear overrides", () => ApplyChannels(ch, i => Synth.SetOverride(i, new())))); OpenMenu(menu);
    }
    MenuItem MotorMenu(int channel)
    {
        var menu = new MenuItem { Header = "Arduino" };
        var cfg = Motors.Config;
        void Save(MotorConfig value)
        {
            Motors.Config = settings.Motors = value;
            config?.UpdateMotorRoutes(value);
            try { SaveSettings(); } catch (Exception ex) { Show(ex.Message); }
        }
        if (channel < 0)
        {
            menu.Items.Add(Menu("Play all MIDI channels on stepper motors (auto)", () => Save(Motors.Config with { Step0 = -1, Step1 = -1 }), cfg.Step0 == -1 && cfg.Step1 == -1));
            menu.Items.Add(Menu("Play all MIDI channels on DC motors (auto)", () => Save(Motors.Config with { Dc0 = -1, Dc1 = -1 }), cfg.Dc0 == -1 && cfg.Dc1 == -1));
            menu.Items.Add(Menu("Disable motor routing", () => Save(Motors.Config with { Dc0 = 0, Dc1 = 0, Step0 = 0, Step1 = 0 })));
        }
        else for (int i = 0; i < 4; i++)
        {
            int id = i;
            bool selected = cfg.Route(id) == channel + 1;
            string type = Localization.T(id < 2 ? "DC motor" : "stepper motor");
            menu.Items.Add(Menu($"{Localization.T("Play this MIDI channel on")} {type} #{id % 2}",
                () => Save(Motors.Config.Assign(id, selected ? 0 : channel + 1)), selected));
        }
        return menu;
    }
    void OverrideClipboard(bool copy)
    {
        try
        {
            if (copy)
            {
                var text = Rev134Arguments.Copy(Synth);
                if (text.Length == 0) { Show("No channel overrides or mutes."); return; }
                Clipboard.SetText(text);
                Show("Parameters copied.");
            }
            else
            {
                var words = Clipboard.GetText().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) return;
                Rev134Arguments.Parse(words, settings, true).Apply(Synth);
                Show("Parameters loaded.");
            }
        }
        catch (Exception error) { Show(error.Message); }
    }
    void LockAll()
    {
        foreach (var c in Synth.Snapshot(false))
        {
            int i = c.Number - 1;
            var p = Synth.CurrentInstrument(i);
            Synth.SetOverride(i, c.Override with
            {
                Program = p.Program,
                Msb = p.Msb,
                Lsb = p.Lsb,
                Drum = c.Drum,
                Volume = c.Volume,
                Expression = c.Expression,
                Reverb = c.Reverb,
                Chorus = c.Chorus
            });
        }
    }
    async void ConvertSong(bool ogg)
    {
        if (song == null || exporting != null) return;
        var dialog = new SaveFileDialog
        {
            Filter = ogg ? "Ogg Vorbis (*.ogg)|*.ogg" : "Wave audio (*.wav)|*.wav",
            FileName = Path.GetFileNameWithoutExtension(song.Name) + (ogg ? ".ogg" : ".wav"),
            DefaultExt = ogg ? ".ogg" : ".wav",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        if (!Path.GetExtension(dialog.FileName).Equals(ogg ? ".ogg" : ".wav", StringComparison.OrdinalIgnoreCase))
        {
            Show("Choose a filename with the selected audio extension."); return;
        }
        Synth.Stop(); MidiPanic(); ClearCpuWarning();
        using var cts = new CancellationTokenSource();
        exporting = cts;
        rendered = 0;
        Player.Playing = true;
        Player.Duration = song.Duration;
        Player.Status = Localization.T(ogg ? "Creating OGG file..." : "Creating WAV file...");
        var report = new Progress<double>(value => {
            if (exporting == cts) rendered = value / 100;
        });
        try
        {
            await AudioExport.Render(song, Synth, dialog.FileName, ogg ? 6 : null, report, cts.Token, speed: Synth.Speed);
            Show(ogg ? "OGG file created." : "WAV file created.");
        }
        catch (OperationCanceledException) { Show("Conversion stopped."); }
        catch (Exception ex) { Show(ex.Message); }
        finally { exporting = null; Tick(null, EventArgs.Empty); }
    }
    void GeneralMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Menu("Open MIDI file…", OpenFile));
        var maker = Menu("AI Music Maker…", OpenMusicMaker);
        maker.IsEnabled = exporting == null && loading == null;
        menu.Items.Add(maker);
        if (generatedMidi != null) menu.Items.Add(Menu("Save generated MIDI…", SaveGeneratedMidi));
        foreach (bool ogg in new[] { false, true })
        {
            var convert = Menu(ogg ? "Convert this MIDI file to O_GG..." : "Convert this MIDI file to _WAV...", () => ConvertSong(ogg));
            convert.IsEnabled = song != null;
            menu.Items.Add(convert);
        }
        menu.Items.Add(Menu("Advanced WAV options…", () => Export_Click(this, new RoutedEventArgs())));
        menu.Items.Add(new Separator()); menu.Items.Add(Menu("Override other controls…", () => OpenOverrides()));
        var all = new MenuItem { Header = "_All overrides" };
        all.Items.Add(Menu("_Copy parameters to clipboard", () => OverrideClipboard(true)));
        all.Items.Add(Menu("_Load parameters from clipboard", () => OverrideClipboard(false)));
        all.Items.Add(new Separator());
        all.Items.Add(Menu("_Enable for all channels", LockAll));
        all.Items.Add(Menu("Disable for all channels", Synth.ClearOverrides)); all.Items.Add(Menu("Unmute all MIDI channels", Synth.ClearMute)); menu.Items.Add(all);
        menu.Items.Add(MotorMenu(-1)); menu.Items.Add(Menu("Sound + MIDI Channels", OpenMonitor)); menu.Items.Add(Menu("MIDI Messages", OpenMessages)); menu.Items.Add(Menu("Configuration…", OpenConfig));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu("_About BaWaMI…", () => new AboutWindow { Owner = this }.ShowDialog()));
        OpenMenu(menu);
    }
    void Keys(object s, KeyEventArgs e)
    {
        if (exporting != null)
        {
            if (e.Key is Key.MediaStop or Key.V) { FlashButton("stop"); exporting.Cancel(); }
            e.Handled = true; return;
        }
        if (e.Key == Key.O && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { FlashButton("open"); OpenFile(); e.Handled = true; }
        else if (e.Key is Key.Z or Key.MediaPreviousTrack) { FlashButton("rewind"); Seek(0); e.Handled = true; }
        else if (e.Key == Key.X) { FlashButton("play"); if (outputReady) StartPlayback(); e.Handled = true; }
        else if (e.Key == Key.C || e.Key == Key.MediaPlayPause) { FlashButton("play"); PlayPause(); e.Handled = true; }
        else if (e.Key == Key.V || e.Key == Key.MediaStop) { FlashButton("stop"); ResetMidi(); e.Handled = true; }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && (e.Key == Key.Left || e.Key == Key.Right)) { Seek(Synth.Position + (e.Key == Key.Left ? -10 : 10)); e.Handled = true; }
    }
    public async Task TestTone() { if (Synth.Playing) { Show("Stop playback before the test."); return; } if (!outputReady) return; Synth.Live(0x90, 69, 110); await Task.Delay(450); Synth.Live(0x80, 69, 0); Synth.Panic(); }
    void CloseInput() { if (midiIn == null) return; try { midiIn.Stop(); } catch { } midiIn.Dispose(); midiIn = null; Synth.Panic(); }
    void SendMidi(Engine.MidiMessage m, bool forceSysex = false)
    {
        if (Volatile.Read(ref midiOut) == null) return;
        if (m.Status is 0xf0 or 0xf7) { if ((!settings.SendSysEx && !forceSysex) || m.Data == null) return; }
        else if ((m.Status & 0xf0) < 0x80 || (m.Status & 0xf0) > 0xe0) return;
        midiQueue.Submit(m);
    }
    // Invoked only on the external MIDI worker, with midiLock held.
    void SendMidiNow(Engine.MidiMessage m)
    {
        try
        {
            if (m.Status is 0xf0 or 0xf7)
            {
                if (m.Data == null) return; var bytes = m.Data;
                if (bytes.Length > 0 && bytes[0] != 0xf0 && m.Status == 0xf0) bytes = new byte[] { 0xf0 }.Concat(bytes).ToArray();
                if (bytes.Length >= 2 && bytes[0] == 0xf0 && bytes[^1] == 0xf7) midiOut?.SendBuffer(bytes);
            }
            else midiOut?.Send(m.Status | (m.A << 8) | (m.B << 16));
        }
        catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => { if (!closed) Show(ex.Message); })); }
    }
    void MidiPanic() { if (Volatile.Read(ref midiOut) != null) midiQueue.Panic(); }
    void MidiPanicNow() { if (midiOut == null) return; try { for (int i = 0; i < 16; i++) midiOut.Send(0xB0 | i | (120 << 8)); } catch { } }
    void CloseMidiOut() { midiQueue.Discard(); lock (midiLock) { MidiPanicNow(); midiOut?.Dispose(); midiOut = null; } }
    void Log(Engine.MidiMessage m, string source)
    {
        if (launch.ConsoleMode && launch.StdMidiSeparator is { } separator) WriteStdMidi(m, separator);
        if (launch.ConsoleMode && launch.InfoLevel >= 2) try { Console.Out.WriteLine($"[{source}] {m.Time:F3}s {m.Status:X2} {m.A:X2} {m.B:X2}"); } catch { }
        if (!captureMessages || (m.Status & 0xf0) < 0x80) return;
        lock (logLock)
        {
            var safety = settings.Engine.Safety;
            if (m.Status == 0xff && m.A == 5 && (safety.Workplace || safety.HideLyrics)) return;
            if ((m.Status is 0xf0 or 0xf7) && (safety.Workplace || safety.HideGraphics || safety.FilterText)) return;
            if (log.Count >= 4096) log.Dequeue(); log.Enqueue(new(m.Time, source, (m.Status & 0xf0) == 0xf0 ? 0 : (m.Status & 15) + 1, m.Status, m.A, m.B, m.Data, ++messageSequence, source == "File" ? Synth.EventIndex : -1, source == "File" ? Synth.LastSlot : -1));
        }
    }
    static void WriteStdMidi(Engine.MidiMessage m, byte[] separator)
    {
        try
        {
            byte[] bytes;
            if (m.Data is { Length: > 0 } data) bytes = data;
            else
            {
                int status = m.Status & 0xff;
                int dataLength = (status is 0xc0 or 0xd0 || status >= 0xf1 && status <= 0xf3) ? 1 : 2;
                bytes = dataLength == 1 ? new[] { (byte)status, (byte)(m.A & 127) } : new[] { (byte)status, (byte)(m.A & 127), (byte)(m.B & 127) };
            }
            var stream = Console.OpenStandardOutput();
            var hex = System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(bytes));
            stream.Write(hex); stream.Write(separator); stream.Flush();
        }
        catch { }
    }
    public MessageRow[] ReadLog() { lock (logLock) return log.ToArray(); }
    public void ClearLog() { lock (logLock) log.Clear(); }
    internal void InvalidateLocalizedDisplay() { Player.InvalidateVisual(); }
    void OpenConfig() { if (config != null) { config.Activate(); return; } config = new ConfigWindow(this, settings); config.Closed += (_, _) => config = null; config.Show(); }
    internal int InternalView => messages != null ? 2 : monitor != null ? 1 : 0;
    internal void SelectInternalView(int index)
    {
        if (index != 1) monitor?.Close();
        if (index != 2) messages?.Close();
        if (index == 1) OpenMonitor();
        if (index == 2) OpenMessages();
    }
    void Monitor_Click(object s, RoutedEventArgs e) => OpenMonitor();
    public void OpenMonitor() { if (monitor != null) { monitor.Activate(); return; } monitor = new MonitorWindow(this, Synth); monitor.Closed += (_, _) => monitor = null; monitor.Show(); }
    void Messages_Click(object s, RoutedEventArgs e) => OpenMessages();
    public void OpenMessages() { if (messages != null) { messages.Activate(); return; } messages = new MessagesWindow(this); captureMessages = true; messages.Closed += (_, _) => { captureMessages = false; messages = null; }; messages.Show(); }
    void Overrides_Click(object s, RoutedEventArgs e) => OpenOverrides();
    public void OpenOverrides(int ch = 0) { if (overrides != null) { overrides.Select(ch); overrides.Activate(); return; } overrides = new OverrideWindow(this, Synth, ch); overrides.Closed += (_, _) => overrides = null; overrides.Show(); }
    void Library_Click(object s, RoutedEventArgs e) => OpenLibrary();
    public void OpenLibrary() { if (library != null) { library.Activate(); return; } library = new InstrumentWindow(this, Synth, false); library.Closed += (_, _) => library = null; library.Show(); }
    void Export_Click(object s, RoutedEventArgs e) { if (song == null) { Show("Open a MIDI file first."); return; } new ExportWindow(this, song, Synth).ShowDialog(); }
}