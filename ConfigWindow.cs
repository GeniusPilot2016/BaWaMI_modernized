// BaWaMI-modernized - Vibecoded remake of Robbi-985's (aka SomethingUnreal's) original BaWaMI (Basic Waveform MIDI Software Synthesizer).
// Copyright (C) 2026 GeniusPilot2016
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using Bawami.Engine;
using NAudio.Wave;
using NAudio.Midi;
using System.Windows.Interop;
using System.Runtime.InteropServices;
namespace Bawami;

public sealed class ConfigWindow : Window
{
    static readonly Brush Face = new SolidColorBrush(Color.FromRgb(240, 240, 240));
    readonly MainWindow owner;
    AppSettings draft;
    // The reference screenshot is 125% (120 DPI). All existing coordinates
    // are reference pixels, with Put subtracting its 33-pixel title bar.
    // The actual client size is 520 x 400 DIPs at every Windows DPI.
    const double ReferenceScale = .8;
    const double ReferenceFontSize = 13.75;
    static readonly FontFamily ConfigFont = new("Microsoft Sans Serif");
    readonly Canvas root = new()
    {
        Width = 650,
        Height = 500,
        ClipToBounds = true,
        Background = Face,
        LayoutTransform = new ScaleTransform(ReferenceScale, ReferenceScale)
    };
    readonly Canvas[] pages = Enumerable.Range(0, 9).Select(_ => new Canvas { Width = 650, Height = 500 }).ToArray();
    readonly Button[] tabs = new Button[9];
    readonly TextBlock help = new() { Text = "(Move mouse over any item for more information.)", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 2, 3, 2) };
    readonly ScrollViewer helpScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false };
    readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    ScopePlot? modPreview; CheckBox? animate;
    Button? apply, arduinoWarning;
    int current; bool building = true, dirty; double phase;
    static readonly string[] names = { "Sound system", "Interface", "MIDI params", "Mod shape", "MIDI in", "MIDI out", "Instruments", "PC speaker", "Arduino" };
    static readonly string[] icons = { "cwsound", "cwgui", "cwmidicc", "cwmodsha", "cwmidiin", "cwmidiou", "cwinst", "cwpcspk", "cward" };
    public ConfigWindow(MainWindow owner, AppSettings settings)
    {
        this.owner = owner; draft = settings with { ChannelMap = (int[])settings.ChannelMap.Clone() };
        Owner = owner; Icon = owner.Icon; Title = "Configuration"; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ClassicTheme.Apply(this); var classicControls = new ResourceDictionary { Source = new Uri("ConfigurationControls.xaml", UriKind.Relative) }; foreach (var key in classicControls.Keys) Resources[key] = classicControls[key]; Background = Face; FontFamily = ConfigFont; FontSize = ReferenceFontSize; Content = root;
        foreach (var p in pages) { root.Children.Add(p); p.Visibility = Visibility.Collapsed; Outline(p, 0, 84, 650, 279); }
        BuildSound(pages[0]); BuildInterface(pages[1]); BuildParams(pages[2]); BuildMod(pages[3]); BuildInput(pages[4]); BuildOutput(pages[5]); BuildInstruments(pages[6]); BuildSpeaker(pages[7]); BuildArduino(pages[8]);
        for (int i = 0; i < 9; i++)
        {
            int index = i; var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; panel.Children.Add(new Image { Source = ClassicSurface.Asset("icon/config/" + icons[i] + ".bmp", true), Width = 17, Height = 17, Margin = new Thickness(0, 0, 4, 0) }); panel.Children.Add(new TextBlock { Text = names[i], VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = panel, FontFamily = ConfigFont, FontSize = ReferenceFontSize, Padding = new Thickness(1), MinHeight = 0, Background = Face, Margin = new Thickness(0) }; tabs[i] = b; root.Children.Add(b); b.Click += (_, _) => Select(index);
        }
        Btn(root, 12, 374, 130, 39, "Reload instruments", () => { owner.Synth.ReloadPresets(); Message("Instruments reloaded."); }, Brushes.Lime);
        Btn(root, 502, 374, 139, 39, "Reset MIDI System", () => { owner.ResetMidi(); Message("MIDI System reset."); }, Brushes.Red);
        arduinoWarning = Btn(root, 170, 372, 302, 42, "These controls are incomplete/buggy! Use\nat your own risk.", () => { }, Brushes.Red); arduinoWarning.Foreground = Brushes.Yellow; arduinoWarning.FontWeight = FontWeights.Bold; arduinoWarning.IsHitTestVisible = false;
        var helpBody = new Grid { MinHeight = 99 };
        helpBody.Children.Add(help); helpScroll.Content = helpBody;
        Put(root, new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = helpScroll }, 241, 423, 400, 101);
        MouseMove += (_, e) => { if (e.OriginalSource is FrameworkElement el) { while (el != null) { if (el.ToolTip is string t) { Message(t); break; } el = VisualTreeHelper.GetParent(el) as FrameworkElement; } } };
        previewTimer.Tick += (_, _) => { if (current == 3 && animate?.IsChecked == true) { phase = (phase + .025) % 1; Preview(); } }; previewTimer.Start();
        Closing += (_, e) => { if (dirty && !Commit()) { var choice = MessageBox.Show(this, "The settings could not be applied. Close and discard the unapplied changes?", "Configuration", MessageBoxButton.YesNo, MessageBoxImage.Warning); e.Cancel = choice != MessageBoxResult.Yes; } }; Closed += (_, _) => previewTimer.Stop();
        building = false; Select(0);
    }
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
        var handle = new WindowInteropHelper(this).Handle;
        // COLORREF is 0x00BBGGRR. Use the supplied light-gray native
        // configuration caption. Unsupported DWM attributes are ignored.
        int lightgray = 0x00F0F0F0;
        int black = 0x00000000;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref black, sizeof(int));
    }
    static void Put(Canvas c, FrameworkElement e, double x, double y, double w, double h)
    { e.Width = w; e.Height = h; e.Margin = new Thickness(0); if (e is Control ctl) { ctl.FontFamily = ConfigFont; ctl.FontSize = ReferenceFontSize; ctl.MinHeight = 0; ctl.MinWidth = 0; } Canvas.SetLeft(e, x); Canvas.SetTop(e, y - 33); c.Children.Add(e); }
    static void Outline(Canvas c, double x, double y, double w, double h) => Put(c, new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) }, x, y, w, h);
    // Labels use the original explicit line breaks. Measure with the actual
    // font and DPI so a slightly wider font cannot introduce a clipped line.
    static void FitLabel(TextBlock t)
    {
        if (string.IsNullOrEmpty(t.Text)) return;
        double width = Math.Max(1, t.Width - t.Padding.Left - t.Padding.Right - 2);
        double height = Math.Max(1, t.Height - t.Padding.Top - t.Padding.Bottom - 1);
        double size = ReferenceFontSize;
        var typeface = new Typeface(ConfigFont, t.FontStyle, t.FontWeight, t.FontStretch);
        double dpi = VisualTreeHelper.GetDpi(t).PixelsPerDip;
        for (int i = 0; i < 3; i++)
        {
            var measure = new FormattedText(t.Text, CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, typeface, size, Brushes.Black, dpi);
            double factor = Math.Min(width / Math.Max(1, measure.WidthIncludingTrailingWhitespace),
                height / Math.Max(1, measure.Height));
            if (factor >= 1) break;
            size = Math.Max(1, size * factor * .995);
        }
        t.FontSize = size;
    }
    static TextBlock FixedText(string text, double width, double height, bool center = false)
    {
        var t = new TextBlock
        {
            Text = text,
            Width = width,
            Height = height,
            FontFamily = ConfigFont,
            FontSize = ReferenceFontSize,
            TextWrapping = TextWrapping.NoWrap,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        t.Loaded += (_, _) => FitLabel(t);
        FitLabel(t);
        return t;
    }
    static void SetLabelText(TextBlock t, string text)
    {
        t.Text = text;
        FitLabel(t);
    }
    static void Group(Canvas c, double x, double y, double w, double h, string title)
    {
        Outline(c, x, y, w, h);
        var t = FixedText(title, Math.Min(w - 15, Math.Max(45, title.Length * 7.4)), 17);
        t.Background = Face; t.Padding = new Thickness(3, 0, 3, 0);
        Put(c, t, x + 8, y - 8, t.Width, t.Height);
    }
    static TextBlock Label(Canvas c, double x, double y, double w, double h, string text, bool center = false)
    {
        var t = FixedText(text, w, h, center);
        Put(c, t, x, y, w, h);
        return t;
    }
    static Button Btn(Canvas c, double x, double y, double w, double h, string label, Action click, Brush? fill = null)
    { var b = new Button { Content = label, Background = fill ?? Face, Padding = new Thickness(0) }; Put(c, b, x, y, w, h); b.Click += (_, _) => click(); return b; }
    CheckBox Check(Canvas c, double x, double y, double w, string text, bool value, Action<bool>? change = null, string? tip = null)
    { var b = new CheckBox { Content = FixedText(text, Math.Max(1, w - 19), 20), IsChecked = value, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = tip ?? TooltipText(text), IsEnabled = change != null }; Put(c, b, x, y, w, 20); if (change != null) b.Click += (_, _) => { change(b.IsChecked == true); Changed(); }; else b.ToolTip = "Retained from the original interface; this option is not implemented in the port."; return b; }
    RadioButton Radio(Canvas c, double x, double y, double w, string text, string group, bool value, Action change)
    { var b = new RadioButton { GroupName = group, Content = FixedText(text, Math.Max(1, w - 19), 20), IsChecked = value, VerticalContentAlignment = VerticalAlignment.Center }; Put(c, b, x, y, w, 20); b.Click += (_, _) => { change(); Changed(); }; return b; }
    ComboBox Combo(Canvas c, double x, double y, double w, IEnumerable<string> items, int selected, Action<int>? change = null)
    {
        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
        itemStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        var b = new ComboBox
        {
            ItemsSource = items.ToArray(),
            SelectedIndex = selected,
            Padding = new Thickness(3, 0, 1, 0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center,
            ItemContainerStyle = itemStyle,
            IsEnabled = change != null
        };
        Put(c, b, x, y, w, 24);
        if (change != null) b.SelectionChanged += (_, _) => {
            if (b.SelectedIndex >= 0) { change(b.SelectedIndex); Changed(); }
        };
        return b;
    }
    Slider Slide(Canvas c, double x, double y, double w, double min, double max, double val, Action<double>? change, int ticks = 10, double h = 27, bool vertical = false)
    { var b = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(val, min, max), TickFrequency = (max - min) / ticks, TickPlacement = TickPlacement.BottomRight, Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, IsEnabled = change != null }; Put(c, b, x, y, w, h); if (change != null) { b.ValueChanged += (_, _) => { change(b.Value); dirty = true; if (current == 0 && apply != null) apply.IsEnabled = true; Preview(); }; b.PreviewMouseLeftButtonUp += (_, _) => Changed(); b.PreviewKeyUp += (_, _) => Changed(); } return b; }
    TextBox Num(Canvas c, double x, double y, double w, double val, Action<double>? change, double min = 0, double max = 10000, int decimals = 0)
    { var b = new TextBox { Text = val.ToString("F" + decimals, CultureInfo.InvariantCulture), IsEnabled = change != null, Padding = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center }; Put(c, b, x, y, w, 23); if (change != null) b.LostKeyboardFocus += (_, _) => { if (double.TryParse(b.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)) { n = Math.Clamp(n, min, max); change(n); b.Text = n.ToString("F" + decimals, CultureInfo.InvariantCulture); Changed(); } }; return b; }
    void E(Func<EngineOptions, EngineOptions> set) => draft.Engine = set(draft.Engine);
    static readonly Dictionary<string, string> originalHelp = new()
    {
        ["Auto modulation"] = "chkAutoModAllAC",
        ["Attack time"] = "chkAttackTimeAC",
        ["Decay time"] = "chkDecayTimeAC",
        ["Release time"] = "chkReleaseTimeAC",
        ["Also use ZUN's"] = "chkLoopCGZUN",
        ["Mix sound to 8-bit"] = "chk8BitMix",
        ["Use multi-osc"] = "chkUseMultiOsc",
        ["Use filters"] = "chkUseFilters",
        ["Use effects"] = "chkUseEffects",
        ["Use retro percussion"] = "chkUseRetro",
        ["Prefer high FPS over smooth sound"] = "chkNoDoEventsInDI",
        ["Emulate Sound Canvas LCD"] = "chkGUISCLCD",
        ["Unmute all MIDI channels"] = "chkGUIMIDIChanAutoUnmute",
        ["Disable all overrides"] = "chkGUIMIDIChanAutoMODisable",
        ["Start playing immediately"] = "chkGUIAutoPlay",
        ["Attempt to stabilise"] = "chkGUIVolWaveformZC",
        ["Bend sensitivity"] = "chkBendSensitivityAC",
        ["Modulation depth"] = "chkModDepthAC",
        ["Modulation speed"] = "chkModSpeedAC",
        ["Section loop points"] = "chkLoopSection",
        ["Only if 'Loop' is ticked"] = "chkLoopSectionLink",
        ["Global loop points"] = "chkLoopCG",
        ["Scale small bends exponentially"] = "chkBendExp",
        ["Mix with shape #2"] = "chkMWS2Using",
        ["Animate"] = "chkMWSAnimate",
        ["Enable live MIDI input"] = "chkMIDIIn",
        ["Use custom MIDI channel map:"] = "chkMIDIInMap",
        ["Enable MIDI output"] = "chkMIDIOut",
        ["Send file playback"] = "chkMIDIOutSendFile",
        ["Echo live MIDI input"] = "chkMIDIOutSendEcho",
        ["Send SysEx messages"] = "chkMIDIOutSendSysEx",
        ["Decay of volume envelope"] = "chkPCSpkVolUseInstEnv",
        ["MIDI channel expression"] = "chkPCSpkVolUseChanExp",
        ["MIDI channel volume"] = "chkPCSpkVolUseChanVol"
    };
    static string TooltipText(string text)
    {
        if (!originalHelp.TryGetValue(text, out var id)) return text;
        string file = Path.Combine(AppContext.BaseDirectory, "Data", "lang", "English", "tooltip", id + ".txt");
        return File.Exists(file) ? File.ReadAllText(file).Trim().Replace("FMOD", "NAudio") : text;
    }
    void Message(string text)
    {
        if (help.Text != text) { help.Text = text; helpScroll.ScrollToTop(); }
        bool initial = text.StartsWith("(Move mouse");
        help.VerticalAlignment = initial ? VerticalAlignment.Center : VerticalAlignment.Top;
        help.TextAlignment = initial ? TextAlignment.Center : TextAlignment.Left;
    }
    void Changed() { if (building) return; dirty = true; Preview(); if (current == 0) { if (apply != null) apply.IsEnabled = true; } else if (current != 2) Commit(); }
    bool Commit() { if (building) return true; try { owner.ApplySettings(draft with { ChannelMap = (int[])draft.ChannelMap.Clone() }); dirty = false; if (apply != null) apply.IsEnabled = false; return true; } catch (Exception ex) { Message(ex.Message); return false; } }
    void Select(int index)
    {
        if (!building && dirty && !Commit()) return; current = index; if (index == 3) phase = 0; for (int i = 0; i < 9; i++) { pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed; tabs[i].Background = i == index ? Brushes.WhiteSmoke : Face; }
        int[] positions1 = { 2, 178, 324, 491, 650 }, positions2 = { 2, 120, 247, 388, 530, 650 };
        for (int i = 0; i < 9; i++) { bool first = i < 4; int j = first ? i : i - 4; var positions = first ? positions1 : positions2; var b = tabs[i]; b.Width = positions[j + 1] - positions[j]; b.Height = 24; Canvas.SetLeft(b, positions[j]); Canvas.SetTop(b, (first == (index < 4) ? 59 : 35) - 33); }
        if (arduinoWarning != null) arduinoWarning.Visibility = index == 8 ? Visibility.Visible : Visibility.Collapsed; Message("(Move mouse over any item for more information.)"); Preview();
    }
    static string[] Devices(bool input) => Enumerable.Range(0, input ? MidiIn.NumberOfDevices : MidiOut.NumberOfDevices).Select(i => input ? MidiIn.DeviceInfo(i).ProductName : MidiOut.DeviceInfo(i).ProductName).ToArray();
    void BuildSound(Canvas c)
    {
        Group(c, 11, 101, 629, 252, "Sound system"); Label(c, 31, 121, 160, 20, "Driver + device:");
        var dev = new[] { "Default sound device" }.Concat(Enumerable.Range(0, WaveOut.DeviceCount).Select(i => WaveOut.GetCapabilities(i).ProductName)).ToArray();
        Combo(c, 41, 143, 289, dev.Select(s => "[NAudio]  " + s), Math.Max(0, Array.IndexOf(dev, draft.SoundDevice)), i => draft.SoundDevice = dev[i]);
        Label(c, 31, 173, 98, 20, "Buffer length:"); var val = Label(c, 221, 173, 140, 20, ""); int[] samples = { 512, 1024, 2048, 4096, 8192, 16384 }; int selected = Enumerable.Range(0, samples.Length).MinBy(i => Math.Abs(samples[i] - draft.Latency * 44.1)); SetLabelText(val, $"({samples[selected]} = ~{samples[selected] / 44} ms)");
        var slider = Slide(c, 117, 170, 98, 0, 5, selected, v => { int n = samples[(int)Math.Round(v)]; draft.Latency = (int)Math.Round(n / 44.1); SetLabelText(val, $"({n} = ~{n / 44} ms)"); }, 5); slider.IsSnapToTickEnabled = true;
        Check(c, 31, 213, 250, "Mix sound to 8-bit", draft.Engine.Mix8Bit, v => E(o => o with { Mix8Bit = v }));
        Check(c, 31, 233, 250, "Use multi-osc", draft.Engine.MultiOsc, v => E(o => o with { MultiOsc = v })); Check(c, 31, 253, 250, "Use filters", draft.Engine.Filters, v => E(o => o with { Filters = v })); Check(c, 31, 273, 250, "Use effects", draft.Engine.Effects, v => E(o => o with { Effects = v })); Check(c, 31, 293, 250, "Use retro percussion", draft.Engine.RetroPercussion, v => E(o => o with { RetroPercussion = v })); Check(c, 31, 313, 250, "Use glitches", draft.Engine.Glitches, v => E(o => o with { Glitches = v }), "Reduces oscillator update rate for the original lo-fi/glitch effect (approximation).");
        Label(c, 411, 123, 116, 20, "Master volume:"); Slide(c, 526, 120, 99, 0, 1, draft.Gain, v => draft.Gain = v);
        Label(c, 411, 143, 116, 20, "Stereo width:"); Slide(c, 526, 140, 99, 0, 1, draft.Engine.Stereo, v => E(o => o with { Stereo = v }));
        Label(c, 411, 163, 116, 20, "Maximum detune:"); var detune = Slide(c, 526, 160, 99, 0, .5, draft.Engine.Detune, v => E(o => o with { Detune = Math.Round(v, 2) }), 10); detune.SmallChange = .01; detune.ToolTip = "Maximum detune: 0–50 cents";
        Label(c, 411, 204, 112, 42, "Maximum playing\nsound channels:"); int n = draft.Engine.Polyphony;
        foreach (int p in new[] { 8, 16, 24 }) { int y = 205 + Array.IndexOf(new[] { 8, 16, 24 }, p) * 20; Radio(c, 521, y, 75, p.ToString(), "voices", n == p, () => E(o => o with { Polyphony = p })); }
        var custom = Radio(c, 521, 265, 87, "Custom:", "voices", n != 8 && n != 16 && n != 24, () => E(o => o with { Polyphony = Math.Max(1, n) })); Num(c, 600, 263, 30, n, v => { n = (int)v; custom.IsChecked = true; E(o => o with { Polyphony = n }); }, 1, 256);
        apply = Btn(c, 561, 314, 70, 31, "Apply", () => Commit()); apply.IsEnabled = false;
    }
    void BuildInterface(Canvas c)
    {
        Group(c, 11, 101, 629, 252, "Graphical user interface"); Label(c, 55, 121, 125, 20, "Display refresh rate:"); var v = Label(c, 257, 121, 65, 20, $"{draft.Fps} FPS"); Slide(c, 177, 121, 68, 10, 60, draft.Fps, x => { draft.Fps = (int)Math.Round(x); SetLabelText(v, $"{draft.Fps} FPS"); }, 10);
        Group(c, 30, 162, 330, 112, "MIDI channel sound display");
        Radio(c, 42, 183, 305, "Waveform                 (per MIDI channel)", "display", draft.DisplayMode == 2, () => draft.DisplayMode = 2);
        Check(c, 62, 203, 270, "Attempt to stabilise", draft.Stabilize, x => draft.Stabilize = x);
        Radio(c, 42, 224, 305, "Single volume bar       (per MIDI channel)", "display", draft.DisplayMode == 0, () => draft.DisplayMode = 0);
        Radio(c, 42, 244, 305, "Multiple volume bars  (per sound channel)", "display", draft.DisplayMode == 1, () => draft.DisplayMode = 1);
        Check(c, 391, 123, 245, "Prefer high FPS over smooth sound", draft.PreferFps, x => draft.PreferFps = x);
        Check(c, 391, 143, 245, "Show warning if CPU usage too high", draft.CpuWarning, x => draft.CpuWarning = x, "Shows the original warning if the NAudio sound thread repeatedly exceeds its audio-buffer deadline. Clears after 10 seconds, or immediately when sound stops.");
        Check(c, 391, 163, 245, "Emulate Sound Canvas LCD", draft.ShowScope, x => draft.ShowScope = x);
        Label(c, 369, 202, 263, 20, "When a new MIDI file is loaded...");
        Check(c, 391, 223, 245, "Unmute all MIDI channels", draft.ClearMute, x => draft.ClearMute = x);
        Check(c, 391, 243, 245, "Disable all overrides", draft.ClearOverrides, x => draft.ClearOverrides = x);
        Check(c, 391, 263, 245, "Start playing immediately", draft.AutoPlay, x => draft.AutoPlay = x);
        Label(c, 72, 290, 42, 23, "Skin:"); Combo(c, 112, 290, 167, new[] { "Default" }, 0, _ => { });
        Label(c, 38, 316, 75, 23, "Language:"); Combo(c, 112, 318, 167, new[] { "English (UK)" }, 0, _ => { });
        Label(c, 319, 317, 134, 25, "Internal info to show:"); Combo(c, 451, 318, 178, new[] { "None", "Sound + MIDI Channels", "MIDI Messages" }, owner.InternalView, owner.SelectInternalView);
    }
    void BuildParams(Canvas c)
    {
        Group(c, 11, 101, 629, 252, "Allow changes to these parameters (some default values can also be specified)"); Outline(c, 11, 122, 320, 152); Outline(c, 331, 122, 309, 152);
        Check(c, 21, 132, 151, "Bend sensitivity", draft.Engine.PitchBend, v => E(o => o with { PitchBend = v })); Num(c, 171, 129, 39, draft.Engine.BendRange, v => E(o => o with { BendRange = v }), 0, 24, 2); Label(c, 215, 132, 100, 20, "semitones");
        Check(c, 21, 152, 150, "Modulation depth", draft.Engine.Modulation, v => E(o => o with { Modulation = v })); Num(c, 171, 149, 39, draft.Engine.ModDepth, v => E(o => o with { ModDepth = v }), 0, 24, 2); Label(c, 215, 152, 100, 20, "semitones");
        Check(c, 21, 172, 150, "Modulation speed", draft.Engine.ModSpeedChanges, v => E(o => o with { ModSpeedChanges = v })); Num(c, 171, 169, 39, draft.Engine.ModSpeed, v => E(o => o with { ModSpeed = v }), .1, 30, 2); Label(c, 215, 172, 80, 20, "Hz");
        Check(c, 21, 192, 150, "Auto modulation", draft.Engine.AutoModChanges, v => E(o => o with { AutoModChanges = v }));
        Check(c, 21, 212, 150, "Section loop points", draft.Engine.SectionLoop, v => E(o => o with { SectionLoop = v })); Check(c, 171, 212, 156, "Only if 'Loop' is ticked", draft.Engine.SectionRequiresLoop, v => E(o => o with { SectionRequiresLoop = v }));
        Check(c, 21, 232, 150, "Global loop points", draft.Engine.GlobalLoop, v => E(o => o with { GlobalLoop = v })); Check(c, 171, 232, 150, "Also use ZUN's", draft.Engine.ZunLoops, v => E(o => o with { ZunLoops = v }));
        Label(c, 341, 132, 145, 20, "— Reverb mix"); Num(c, 491, 129, 39, draft.Engine.DefaultReverb, v => E(o => o with { DefaultReverb = (int)v }), 0, 127); Label(c, 535, 132, 75, 20, "/ 127"); Label(c, 341, 152, 145, 20, "— Chorus mix"); Num(c, 491, 149, 39, draft.Engine.DefaultChorus, v => E(o => o with { DefaultChorus = (int)v }), 0, 127); Label(c, 535, 152, 75, 20, "/ 127");
        Check(c, 341, 173, 145, "Attack time", draft.Engine.AttackChanges, v => E(o => o with { AttackChanges = v })); Check(c, 491, 173, 143, "Decay time", draft.Engine.DecayChanges, v => E(o => o with { DecayChanges = v })); Check(c, 341, 193, 145, "Release time", draft.Engine.ReleaseChanges, v => E(o => o with { ReleaseChanges = v })); Check(c, 491, 193, 143, "Portamento", draft.Engine.Portamento, v => E(o => o with { Portamento = v }));
        Label(c, 464, 213, 80, 20, "Tuning:"); string[] tuning = { "Master", "Channel", "S/O", "SN", "Bulk" }; for (int i = 0; i < 5; i++)
        {
            int j = i; var o = draft.Engine;
            bool enabled = j switch { 0 => o.MasterTuning, 1 => o.Tuning, 2 => o.ScaleTuning, 3 => o.SingleTuning, _ => o.BulkTuning };
            Check(c, 361 + i * 60, 231, 20, "", enabled, v => E(x => j switch {
                0 => x with { MasterTuning = v },
                1 => x with { Tuning = v },
                2 => x with { ScaleTuning = v },
                3 => x with { SingleTuning = v },
                _ => x with { BulkTuning = v }
            })); Label(c, 347 + i * 60, 251, 50, 20, tuning[i], true);
        }
        Check(c, 21, 282, 300, "Scale small bends exponentially", draft.Engine.ExponentialBend, v => E(o => o with { ExponentialBend = v }));
        Btn(c, 331, 324, 150, 21, "Update playback", () => Commit(), Brushes.LightGreen);
        Btn(c, 482, 324, 150, 21, "Standard defaults", () => { E(o => o with { PitchBend = true, Modulation = true, ModSpeedChanges = true, AutoModChanges = true, AttackChanges = true, DecayChanges = true, ReleaseChanges = true, ZunLoops = false, BendRange = 2, ModDepth = 1, ModSpeed = 6, SectionLoop = true, GlobalLoop = true, SectionRequiresLoop = true, Tuning = true, MasterTuning = true, ScaleTuning = true, SingleTuning = true, BulkTuning = true, DefaultReverb = 32, DefaultChorus = 0, ExponentialBend = false }); c.Children.Clear(); Outline(c, 0, 84, 650, 279); BuildParams(c); Commit(); }, Brushes.LightCoral);
    }
    void BuildMod(Canvas c)
    {
        Group(c, 11, 101, 629, 252, "Modulation waveform shape"); Label(c, 60, 133, 100, 20, "Preview:"); modPreview = new ScopePlot { Classic = true }; Put(c, modPreview, 31, 154, 109, 109);
        animate = Check(c, 31, 266, 110, "Animate", true, v => { phase = 0; Preview(); }); Group(c, 161, 131, 229, 152, "Basic shape #1"); Group(c, 400, 131, 230, 212, "");
        Check(c, 410, 122, 190, "Mix with shape #2", draft.Engine.ModShape2Enabled, v => { phase = 0; E(o => o with { ModShape2Enabled = v }); Preview(); });
        string[] ss = { "Half-Sine", "Sine", "Square", "Triangle Up", "Triangle Down", "Sawtooth" }; int[] ids = { 5, 0, 1, 2, 3, 4 }; for (int i = 0; i < 6; i++) { int n = ids[i]; Radio(c, 172, 153 + i * 20, 208, ss[i], "shape1", draft.Engine.ModShape1 == n, () => { phase = 0; E(o => o with { ModShape1 = n }); Preview(); }); Radio(c, 412, 153 + i * 20, 208, ss[i], "shape2", draft.Engine.ModShape2 == n, () => { phase = 0; E(o => o with { ModShape2 = n }); Preview(); }); }
        Label(c, 118, 322, 50, 20, "Mix:"); var mix = Slide(c, 171, 322, 216, 0, 1, draft.Engine.ModMix, v => E(o => o with { ModMix = v })); Btn(c, 161, 303, 18, 18, "1", () => { mix.Value = 0; Changed(); }); Btn(c, 267, 303, 18, 18, "v", () => { mix.Value = .5; Changed(); }); Btn(c, 372, 303, 18, 18, "2", () => { mix.Value = 1; Changed(); });
        Label(c, 430, 291, 72, 20, "X Offset:"); var offset = Slide(c, 500, 292, 115, 0, 1, draft.Engine.ModOffset, v => E(o => o with { ModOffset = v })); Btn(c, 493, 318, 16, 17, "~", () => { offset.Value = 0; Changed(); }); Btn(c, 549, 318, 16, 17, "~", () => { offset.Value = .5; Changed(); }); Preview();
    }
    void Preview()
    {
        if (modPreview == null) return;
        var o = draft.Engine;
        var samples = new float[257];
        for (int i = 0; i < samples.Length; i++)
        {
            double x = i / (double)(samples.Length - 1) + phase;
            samples[i] = (float)Synth.ModulationSample(o, x);
        }
        modPreview.Update(samples);
    }
    void BuildInput(Canvas c)
    {
        Group(c, 11, 101, 629, 252, ""); var list = Devices(true); string selected = draft.InputDevice; ComboBox? activeCombo = null; var enable = Check(c, 21, 93, 245, "Enable live MIDI input", selected != "Disabled", v => { draft.InputDevice = v ? (activeCombo?.SelectedItem as string ?? list.FirstOrDefault() ?? "Disabled") : "Disabled"; }); Label(c, 31, 122, 245, 20, "MIDI input device to use:");
        var combo = Combo(c, 41, 143, 229, list, Array.IndexOf(list, selected), i => { if (enable.IsChecked == true) draft.InputDevice = list[i]; });
        activeCombo = combo; if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0;
        Btn(c, 272, 143, 80, 26, "< Refresh", () => { list = Devices(true); combo.ItemsSource = list; combo.SelectedIndex = Array.IndexOf(list, draft.InputDevice); if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0; });
        var curve = new ScopePlot { Classic = true }; Put(c, curve, 52, 224, 108, 108); void Curve(double v) => curve.Update(Enumerable.Range(0, 128).Select(i => (float)(Math.Pow(i / 127.0, Math.Pow(4, 1 - 2 * v)) * 2 - 1)).ToArray());
        Check(c, 31, 202, 300, "Use custom note velocity curve:", draft.CustomVelocity, v => draft.CustomVelocity = v); Slide(c, 165, 224, 25, 0, 1, draft.VelocityCurve, v => { draft.VelocityCurve = v; Curve(v); }, 8, 108, true); Curve(draft.VelocityCurve); Label(c, 73, 332, 90, 20, "(Louder)", true);
        Check(c, 421, 122, 218, "Use custom MIDI channel map:", draft.CustomMap, v => draft.CustomMap = v);
        var map = new ChannelMap(draft.ChannelMap); map.Changed += () => Changed(); Put(c, map, 442, 144, 189, 189);
    }
    void BuildOutput(Canvas c)
    {
        Group(c, 11, 101, 629, 222, ""); var list = Devices(false); ComboBox? activeCombo = null; var enable = Check(c, 21, 93, 240, "Enable MIDI output", draft.OutputDevice != "Disabled", v => draft.OutputDevice = v ? (activeCombo?.SelectedItem as string ?? list.FirstOrDefault() ?? "Disabled") : "Disabled");
        Label(c, 31, 122, 240, 20, "MIDI output device to use:"); var combo = Combo(c, 41, 143, 229, list, Array.IndexOf(list, draft.OutputDevice), i => { if (enable.IsChecked == true) draft.OutputDevice = list[i]; }); activeCombo = combo; if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0;
        Btn(c, 272, 143, 80, 26, "< Refresh", () => { list = Devices(false); combo.ItemsSource = list; combo.SelectedIndex = Array.IndexOf(list, draft.OutputDevice); if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0; });
        Check(c, 31, 191, 245, "Send file playback", draft.SendFile, v => draft.SendFile = v); Check(c, 31, 211, 245, "Echo live MIDI input", draft.EchoInput, v => draft.EchoInput = v); Check(c, 31, 231, 245, "Send SysEx messages", draft.SendSysEx, v => draft.SendSysEx = v); Check(c, 31, 251, 235, "Send \"Reset\" at start of playback:", draft.ResetAtStart, v => draft.ResetAtStart = v);
        Combo(c, 261, 250, 99, new[] { "GM1 Reset", "GM2 Reset", "GS Reset", "XG Reset" }, draft.ResetType, i => draft.ResetType = i);
    }
    void BuildInstruments(Canvas c)
    {
        Group(c, 11, 101, 629, 202, "Instrument editor"); Label(c, 24, 173, 604, 24, "A built-in instrument file editor might be here in the future.", true);
        var label = Label(c, 24, 213, 604, 55, "If you are looking for the old controls to change a MIDI channel's instrument, you can now override\n(and lock!) the instrument by clicking the instrument name on the main window instead.", true); label.ToolTip = "Double-click to browse the instrument files."; label.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) owner.OpenLibrary(); };
    }
    void BuildSpeaker(Canvas c)
    {
        Group(c, 11, 101, 629, 202, "");
        CheckBox? use = null;
        use = Check(c, 21, 92, 230, "Use PC speaker", draft.Backend == 1, v => {
            if (v && !PcSpeaker.HasEmbeddedModule)
            {
                if (use != null) use.IsChecked = false;
                draft.Backend = 0;
                MessageBox.Show(this, "The signed PcSpeaker.bin resource is missing. Add Modules/PcSpeaker.bin to the project and rebuild.", "PC speaker", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            draft.Backend = v ? 1 : 0;
        }, "Enable the physical PC speaker using the embedded PawnIO PcSpeaker module.");
        Group(c, 21, 132, 269, 160, "Arpeggio"); Label(c, 31, 151, 157, 40, "A full cycle of notes\nshould ideally last:"); Num(c, 191, 162, 30, draft.Cycle, v => draft.Cycle = (int)v, 0, 500); Label(c, 225, 162, 61, 23, "ms");
        Label(c, 31, 203, 157, 40, "Each note must be played\nfor at least:"); Num(c, 191, 213, 30, draft.Slice, v => draft.Slice = (int)v, 1, 100); Label(c, 225, 213, 61, 23, "ms");
        Label(c, 31, 252, 157, 42, "The waveform of a (low)\nnote must complete:"); Num(c, 191, 263, 30, draft.MinWaveCycles, v => draft.MinWaveCycles = (int)v, 0, 20); Label(c, 225, 263, 61, 23, "cycle(s)");
        Label(c, 321, 122, 105, 41, "Lowest note\nallowed:"); string[] pitch = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }; var notes = Enumerable.Range(12, 84).ToArray(); double Hz(int n) => PitMath.LowestNoteHz(n); int idx = Enumerable.Range(0, notes.Length).MinBy(i => Math.Abs(Hz(notes[i]) - draft.Minimum));
        string NoteInfo(int n) => $"(Note {n})  ({Hz(n):F1} Hz)";
        var note = Label(c, 500, 129, 138, 24, NoteInfo(notes[idx])); Combo(c, 431, 130, 59, notes.Select(n => $"{pitch[n % 12]} {n / 12}"), idx, i => { draft.Minimum = Hz(notes[i]); SetLabelText(note, NoteInfo(notes[i])); });
        Label(c, 321, 171, 110, 21, "Cutoff volume:"); var cut = Label(c, 571, 171, 64, 22, $"{draft.Cutoff * 100:0} %"); Slide(c, 427, 172, 130, 0, 1, draft.Cutoff, v => { draft.Cutoff = v; SetLabelText(cut, $"{v * 100:0} %"); });
        Label(c, 331, 202, 225, 20, "Take into consideration..."); Check(c, 351, 222, 282, "Decay of volume envelope", draft.Engine.SpeakerEnvelope, v => E(o => o with { SpeakerEnvelope = v })); Check(c, 351, 242, 282, "MIDI channel expression", draft.Engine.SpeakerExpression, v => E(o => o with { SpeakerExpression = v })); Check(c, 351, 262, 282, "MIDI channel volume", draft.Engine.SpeakerVolume, v => E(o => o with { SpeakerVolume = v }));
    }
    internal void UpdateMotorRoutes(MotorConfig value) => draft.Motors = draft.Motors with
    {
        Dc0 = value.Dc0,
        Dc1 = value.Dc1,
        Step0 = value.Step0,
        Step1 = value.Step1
    };
    void BuildArduino(Canvas c)
    {
        var output = owner.Motors;
        int motor = 0, speed = 0;
        bool testing = false;
        MotorCalibration Point() => motor == 0 ? draft.Motors.A : draft.Motors.B;
        Group(c, 11, 101, 629, 202, "Arduino - DC motors");
        Label(c, 126, 122, 30, 23, "#"); Label(c, 180, 122, 150, 22, "Speed:");
        var slider = Slide(c, 181, 143, 444, 0, 511, 0, null, 80);
        slider.IsSnapToTickEnabled = false; slider.SmallChange = 1;
        var button = Btn(c, 31, 143, 81, 25, "Calibrate", () => { });
        var selector = Combo(c, 121, 143, 46, new[] { "0", "1" }, 0, i => { });
        foreach (var row in new[] { 213, 253 }) Put(c, new Border { Background = Brushes.Black }, 22, row, 610, 1);
        Put(c, new Border { Background = Brushes.Black }, 131, 213, 1, 80);
        Label(c, 141, 189, 164, 24, "Lower sync point", true).FontWeight = FontWeights.Bold;
        Label(c, 304, 189, 150, 24, "Current (calculated)", true).FontWeight = FontWeights.Bold;
        Label(c, 494, 189, 144, 24, "Upper sync point", true).FontWeight = FontWeights.Bold;
        Label(c, 39, 220, 94, 24, "Motor speed:"); Label(c, 25, 260, 105, 24, "Frequency (Hz):");
        var low = Num(c, 141, 222, 36, 0, null);
        var high = Num(c, 501, 222, 36, 0, null);
        var now = Num(c, 351, 222, 49, 0, null);
        var freq = Num(c, 351, 262, 56, 0, null);
        Button setLow = null!, setHigh = null!;
        TextBox lowHz = null!, highHz = null!;
        lowHz = Num(c, 141, 262, 52, Point().LowHz, v => Save(Point() with { LowHz = (int)v }), 1, 20000);
        highHz = Num(c, 501, 262, 52, Point().HighHz, v => Save(Point() with { HighHz = (int)v }), 1, 20000);
        setLow = Btn(c, 181, 222, 60, 23, "< Set ^", () => Save(Point() with { Low = speed }));
        setHigh = Btn(c, 541, 222, 60, 23, "< Set ^", () => Save(Point() with { High = speed }));
        Label(c, 24, 316, 48, 21, "Port:");
        var ports = System.IO.Ports.SerialPort.GetPortNames();
        var port = Combo(c, 72, 312, 95, ports, Math.Max(0, Array.IndexOf(ports, draft.Motors.Port)), i => { });
        Btn(c, 173, 312, 66, 24, "Refresh", () => { port.ItemsSource = System.IO.Ports.SerialPort.GetPortNames(); port.SelectedIndex = 0; });
        var connect = Btn(c, 245, 312, 91, 24, "Connect", () => {
            if (output.Active) { testing = false; slider.Value = 0; Refresh(); output.Disconnect(); }
            else if (port.SelectedItem is string name)
            {
                draft.Motors = draft.Motors with { Port = name }; dirty = true;
                if (Commit()) output.Connect(owner.Synth, name);
            }
            else Message("Select the serial port for the BaWaMI Arduino sketch.");
        });
        var status = Label(c, 345, 313, 286, 42, ""); status.TextWrapping = TextWrapping.Wrap; status.TextTrimming = TextTrimming.CharacterEllipsis;
        void Save(MotorCalibration value)
        {
            if (!value.Valid) { Message("Both upper values must exceed their lower values."); Refresh(); return; }
            draft.Motors = motor == 0 ? draft.Motors with { A = value } : draft.Motors with { B = value };
            Changed(); Refresh();
        }
        void Refresh()
        {
            var point = Point();
            low.Text = point.Low.ToString(); high.Text = point.High.ToString();
            lowHz.Text = point.LowHz.ToString(); highHz.Text = point.HighHz.ToString();
            speed = (int)Math.Round(slider.Value);
            now.Text = speed.ToString(); freq.Text = Math.Max(0, point.Frequency(speed)).ToString();
            button.Content = testing ? "Stop" : "Calibrate";
            slider.IsEnabled = setLow.IsEnabled = setHigh.IsEnabled = testing;
            if (testing) output.Calibrate(motor, speed); else output.EndCalibration();
        }
        button.Click += (_, _) => { testing = !testing; slider.Value = 0; Refresh(); };
        selector.SelectionChanged += (_, _) => { motor = selector.SelectedIndex; testing = false; slider.Value = 0; Refresh(); };
        slider.ValueChanged += (_, _) => Refresh();
        previewTimer.Tick += (_, _) => {
            if (status.Text != output.Status) { status.Text = output.Status; status.ToolTip = output.Status; }
            port.IsEnabled = !output.Active;
            connect.Content = output.Active ? "Disconnect" : "Connect";
            button.IsEnabled = output.Status.StartsWith("Connected to ") && output.Active;
            if (testing)
            {
                if (current != 8 || !button.IsEnabled || !IsActive) { testing = false; slider.Value = 0; Refresh(); }
                else output.Calibrate(motor, speed);
            }
        };
        Closed += (_, _) => output.EndCalibration();
        button.IsEnabled = false; Refresh();
    }
}
sealed class ChannelMap : FrameworkElement
{
    readonly int[] map;
    readonly ImageSource background = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Data", "image", "chanmapbevel.bmp")));
    public event Action? Changed;
    public ChannelMap(int[] map) { this.map = map; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); MouseLeftButtonDown += (_, e) => { var p = e.GetPosition(this); int x = (int)Math.Floor((p.X / ActualWidth * 149 - 21) / 8), y = (int)Math.Floor((p.Y / ActualHeight * 149 - 21) / 8); if (x >= 0 && x < 16 && y >= 0 && y < 16) { map[x] = y; InvalidateVisual(); Changed?.Invoke(); } }; }
    protected override void OnRender(DrawingContext d)
    {
        d.DrawImage(background, new Rect(0, 0, ActualWidth, ActualHeight)); double sx = ActualWidth / 149, sy = ActualHeight / 149;
        for (int i = 0; i < 16; i++) if (map.Length > i && map[i] >= 0 && map[i] < 16) d.DrawRectangle(Brushes.White, null, new Rect((22 + i * 8) * sx, (22 + map[i] * 8) * sy, 7 * sx, 7 * sy));
    }
}