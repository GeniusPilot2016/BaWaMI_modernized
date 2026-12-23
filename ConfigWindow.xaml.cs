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
namespace Bawami;

public sealed partial class ConfigWindow : Window
{
    static readonly Brush Face = ControlTheme.SettingsFace;
    readonly MainWindow owner = null!;
    AppSettings draft = null!;
    // Remember the designer font size when an updating label has to shrink.
    static readonly DependencyProperty PreferredSizeProperty =
        DependencyProperty.RegisterAttached("PreferredSize", typeof(double), typeof(ConfigWindow), new PropertyMetadata(double.NaN));

    readonly ContentControl[] pages = Array.Empty<ContentControl>();
    readonly Button[] tabs = Array.Empty<Button>();
    readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    ScopePlot? modPreview; CheckBox? animate;
    Button? apply;
    int current; bool building = true, dirty; double phase;
    // Preview only the XAML when no runtime services are supplied.
    public ConfigWindow() => InitializeComponent();

    public ConfigWindow(MainWindow owner, AppSettings settings) : this()
    {
        this.owner = owner; draft = settings with { ChannelMap = (int[])settings.ChannelMap.Clone() };
        Owner = owner;
        ControlTheme.SettingsCaption(this);
        pages = new ContentControl[] { SoundHost, InterfaceHost, ParamsHost, ModHost, InputHost, OutputHost, InstrumentsHost, SpeakerHost, ArduinoHost, SafetyHost };
        tabs = new Button[] { SoundTab, InterfaceTab, ParamsTab, ModTab, InputTab, OutputTab, InstrumentsTab, SpeakerTab, ArduinoTab, SafetyTab };
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i].Click += (_, _) => Select(index);
        }
        BuildSound((SoundSettings)SoundHost.Content);
        BuildInterface((InterfaceSettings)InterfaceHost.Content);
        BuildParams((ParamsSettings)ParamsHost.Content);
        BuildMod((ModSettings)ModHost.Content);
        BuildInput((InputSettings)InputHost.Content);
        BuildOutput((OutputSettings)OutputHost.Content);
        var editor = (InstrumentsSettings)InstrumentsHost.Content;
        editor.Attach(owner.Synth, owner.OpenLibrary);
        BuildSpeaker((SpeakerSettings)SpeakerHost.Content);
        BuildArduino((ArduinoSettings)ArduinoHost.Content);
        BuildSafety((SafetySettings)SafetyHost.Content);
        ReloadButton.Click += (_, _) => { if (editor.Reload()) Message("Instruments reloaded."); };
        ResetButton.Click += (_, _) => { owner.ResetMidi(); Message("MIDI System reset."); };
        MouseMove += (_, e) => { if (e.OriginalSource is FrameworkElement el) { while (el != null) { if (el.ToolTip is string t) { Message(t); break; } el = VisualTreeHelper.GetParent(el) as FrameworkElement; } } };
        previewTimer.Tick += (_, _) => { if (current == 3 && animate?.IsChecked == true) { phase = (phase + .025) % 1; Preview(); } }; previewTimer.Start();
        Closing += (_, e) => { if (!editor.ConfirmChanges()) { e.Cancel = true; return; } if (dirty && !Commit()) { var choice = MessageBox.Show(this, "The settings could not be applied. Close and discard the unapplied changes?", "Configuration", MessageBoxButton.YesNo, MessageBoxImage.Warning); e.Cancel = choice != MessageBoxResult.Yes; } }; Closed += (_, _) => previewTimer.Stop();
        building = false; Select(0);
    }
    // The old label widths are rather optimistic with some Windows fonts. Fit them to the available space.
    internal static void FitPage(UserControl page)
    {
        if (page.Content is not Canvas canvas) return;
        foreach (var child in canvas.Children)
        {
            if (child is TextBlock label) FitLabel(label);
            if (child is ContentControl { Content: TextBlock text }) FitLabel(text);
        }
    }

    // Labels use the original explicit line breaks. Measure with the actual
    // font and DPI so a slightly wider font cannot introduce a clipped line.
    static void FitLabel(TextBlock t)
    {
        if (string.IsNullOrEmpty(t.Text) || double.IsNaN(t.Width) || double.IsNaN(t.Height)) return;
        double width = Math.Max(1, t.Width - t.Padding.Left - t.Padding.Right - 2);
        double height = Math.Max(1, t.Height - t.Padding.Top - t.Padding.Bottom - 1);
        double size = (double)t.GetValue(PreferredSizeProperty);
        if (double.IsNaN(size)) { size = t.FontSize; t.SetValue(PreferredSizeProperty, size); }
        var typeface = new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch);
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
    static TextBlock SetLabelText(TextBlock t, string text)
    {
        t.Text = text;
        FitLabel(t);
        return t;
    }
    static Button Btn(Button b, Action click)
    {
        b.Click += (_, _) => click();
        return b;
    }
    CheckBox Check(CheckBox b, bool value, Action<bool>? change = null, string? tip = null)
    {
        b.IsChecked = value;
        b.IsEnabled = change != null;
        b.ToolTip = tip ?? TooltipText((b.Content as TextBlock)?.Text ?? "");
        if (change != null) b.Click += (_, _) => { change(b.IsChecked == true); Changed(); };
        else b.ToolTip = "Retained from the original interface; this option is not implemented in the port.";
        return b;
    }
    RadioButton Radio(RadioButton b, bool value, Action change)
    {
        b.IsChecked = value;
        b.Click += (_, _) => { change(); Changed(); };
        return b;
    }
    ComboBox Combo(ComboBox b, IEnumerable<string> items, int selected, Action<int>? change = null)
    {
        b.ItemsSource = items.ToArray();
        b.SelectedIndex = selected;
        b.IsEnabled = change != null;
        if (change != null) b.SelectionChanged += (_, _) => {
            if (b.SelectedIndex >= 0) { change(b.SelectedIndex); Changed(); }
        };
        return b;
    }
    Slider Slide(Slider b, double min, double max, double val, Action<double>? change, int ticks = 10)
    {
        b.Minimum = min;
        b.Maximum = max;
        b.Value = Math.Clamp(val, min, max);
        b.TickFrequency = (max - min) / ticks;
        b.IsEnabled = change != null;
        if (change != null) { b.ValueChanged += (_, _) => { change(b.Value); dirty = true; if (current == 0 && apply != null) apply.IsEnabled = true; Preview(); }; b.PreviewMouseLeftButtonUp += (_, _) => Changed(); b.PreviewKeyUp += (_, _) => Changed(); } return b; }
    TextBox Num(TextBox b, double val, Action<double>? change, double min = 0, double max = 10000, int decimals = 0)
    {
        b.Text = val.ToString("F" + decimals, CultureInfo.InvariantCulture);
        b.IsEnabled = change != null;
        if (change != null) b.LostKeyboardFocus += (_, _) => { if (double.TryParse(b.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)) { n = Math.Clamp(n, min, max); change(n); b.Text = n.ToString("F" + decimals, CultureInfo.InvariantCulture); Changed(); } }; return b; }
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
    // Apply the draft in one go. Keep a copy of the channel mapping so later edits cannot change it accidentally.
    bool Commit() { if (building) return true; try { owner.ApplySettings(draft with { ChannelMap = (int[])draft.ChannelMap.Clone() }); dirty = false; if (apply != null) apply.IsEnabled = false; return true; } catch (Exception ex) { Message(ex.Message); return false; } }
    void Select(int index)
    {
        if (!building && dirty && !Commit()) return; current = index; if (index == 3) phase = 0; for (int i = 0; i < tabs.Length; i++) { pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed; tabs[i].Background = i == index ? Brushes.AliceBlue : Face; tabs[i].BorderBrush = i == index ? Brushes.SteelBlue : Brushes.Silver; }
        PrimaryTabs.RenderTransform = new TranslateTransform(0, index < 4 ? 0 : -24);
        SecondaryTabs.RenderTransform = new TranslateTransform(0, index < 4 ? 0 : 24);
        if (arduinoWarning != null) arduinoWarning.Visibility = index == 8 ? Visibility.Visible : Visibility.Collapsed; Message("(Move mouse over any item for more information.)"); Preview();
    }
    static string[] Devices(bool input) => Enumerable.Range(0, input ? MidiIn.NumberOfDevices : MidiOut.NumberOfDevices).Select(i => input ? MidiIn.DeviceInfo(i).ProductName : MidiOut.DeviceInfo(i).ProductName).ToArray();
    // Content hiding is optional. The audio and MIDI safeguards have their own independent settings.
    void BuildSafety(SafetySettings c)
    {
        var currentSafety=draft.Engine.Safety;
        Check(c.LimitPeaks,currentSafety.LimitPeaks,v=>E(o=>o with{Safety=o.Safety with{LimitPeaks=v}}),"Linked stereo sample limiter for NAudio and export. Physical speaker volume is independent.");
        Check(c.BlockDc,currentSafety.BlockDc,v=>E(o=>o with{Safety=o.Safety with{BlockDc=v}}),"Apply a 10 Hz high-pass filter to both audio channels.");
        Check(c.SmoothAttack,currentSafety.SmoothAttack,v=>E(o=>o with{Safety=o.Safety with{SmoothAttack=v}}),"Fade in melodic voices over the first millisecond to reduce clicks.");
        Check(c.AdaptiveDisplay,currentSafety.AdaptiveDisplay,v=>E(o=>o with{Safety=o.Safety with{AdaptiveDisplay=v}}),"Refresh at up to 12 FPS during sound card overload.");
        Check(c.StrictMidi,currentSafety.StrictMidi,v=>E(o=>o with{Safety=o.Safety with{StrictMidi=v}}),"Require a final end-of-track event. Limit files to 64 MiB, 1,024 tracks, one million events, 1 MiB per payload and 24 hours. Higher limits still apply when disabled.");
        Check(c.Workplace,currentSafety.Workplace,v=>E(o=>o with{Safety=o.Safety with{Workplace=v}}),"Hide all LCD content and omit lyrics and SysEx from the message log. Does not change external MIDI output or file names.");
        Check(c.FilterText,currentSafety.FilterText,v=>E(o=>o with{Safety=o.Safety with{FilterText=v}}),"Mask a short list of English words in LCD text before scrolling. This also omits SysEx from the log.");
        Check(c.HideGraphics,currentSafety.HideGraphics,v=>E(o=>o with{Safety=o.Safety with{HideGraphics=v}}),"Hide LCD images and omit SysEx from the message log.");
        Check(c.HideLyrics,currentSafety.HideLyrics,v=>E(o=>o with{Safety=o.Safety with{HideLyrics=v}}),"Omit lyric events from the internal monitor and new log entries.");
    }
    void BuildSound(SoundSettings c)
    {
        var dev = new[] { "Default sound device" }.Concat(Enumerable.Range(0, WaveOut.DeviceCount).Select(i => WaveOut.GetCapabilities(i).ProductName)).ToArray();
        Combo(c.Combo4, dev.Select(s => "[NAudio]  " + s), Math.Max(0, Array.IndexOf(dev, draft.SoundDevice)), i => draft.SoundDevice = dev[i]);
        var val = c.Label6; int[] samples = { 512, 1024, 2048, 4096, 8192, 16384 }; int selected = Enumerable.Range(0, samples.Length).MinBy(i => Math.Abs(samples[i] - draft.Latency * 44.1)); SetLabelText(val, $"({samples[selected]} = ~{samples[selected] / 44} ms)");
        var slider = Slide(c.Slide7, 0, 5, selected, v => { int n = samples[(int)Math.Round(v)]; draft.Latency = (int)Math.Round(n / 44.1); SetLabelText(val, $"({n} = ~{n / 44} ms)"); }, 5); slider.IsSnapToTickEnabled = true;
        Check(c.CheckMixSoundTo8Bit, draft.Engine.Mix8Bit, v => E(o => o with { Mix8Bit = v }));
        Check(c.CheckUseMultiOsc, draft.Engine.MultiOsc, v => E(o => o with { MultiOsc = v })); Check(c.CheckUseFilters, draft.Engine.Filters, v => E(o => o with { Filters = v })); Check(c.CheckUseEffects, draft.Engine.Effects, v => E(o => o with { Effects = v })); Check(c.CheckUseRetroPercussion, draft.Engine.RetroPercussion, v => E(o => o with { RetroPercussion = v })); Check(c.CheckUseGlitches, draft.Engine.Glitches, v => E(o => o with { Glitches = v }), "Reduces oscillator update rate for the original lo-fi/glitch effect (approximation).");
        Slide(c.Slide15, 0, 1, draft.Gain, v => draft.Gain = v);
        Slide(c.Slide17, 0, 1, draft.Engine.Stereo, v => E(o => o with { Stereo = v }));
        var detune = Slide(c.Slide19, 0, .5, draft.Engine.Detune, v => E(o => o with { Detune = Math.Round(v, 2) }), 10); detune.SmallChange = .01; detune.ToolTip = "Maximum detune: 0–50 cents";
        int n = draft.Engine.Polyphony;
        { int p = 8; Radio(c.Radio8, n == p, () => E(o => o with { Polyphony = p })); }
        { int p = 16; Radio(c.Radio16, n == p, () => E(o => o with { Polyphony = p })); }
        { int p = 24; Radio(c.Radio24, n == p, () => E(o => o with { Polyphony = p })); }
        var custom = Radio(c.RadioCustom, n != 8 && n != 16 && n != 24, () => E(o => o with { Polyphony = Math.Max(1, n) })); Num(c.Num25, n, v => { n = (int)v; custom.IsChecked = true; E(o => o with { Polyphony = n }); }, 1, 256);
        apply = Btn(c.BtnApply, () => Commit()); apply.IsEnabled = false;
    }
    void BuildInterface(InterfaceSettings c)
    {
        var v = SetLabelText(c.Label4, $"{draft.Fps} FPS"); Slide(c.Slide5, 10, 60, draft.Fps, x => { draft.Fps = (int)Math.Round(x); SetLabelText(v, $"{draft.Fps} FPS"); }, 10);
        Radio(c.RadioWaveformPerMIDIChannel, draft.DisplayMode == 2, () => draft.DisplayMode = 2);
        Check(c.CheckAttemptToStabilise, draft.Stabilize, x => draft.Stabilize = x);
        Radio(c.RadioSingleVolumeBarPerMIDIChan, draft.DisplayMode == 0, () => draft.DisplayMode = 0);
        Radio(c.RadioMultipleVolumeBarsPerSound, draft.DisplayMode == 1, () => draft.DisplayMode = 1);
        Check(c.CheckPreferHighFPSOverSmoothSou, draft.PreferFps, x => draft.PreferFps = x);
        Check(c.CheckShowWarningIfCPUUsageTooHi, draft.CpuWarning, x => draft.CpuWarning = x, "Shows the original warning if the NAudio sound thread repeatedly exceeds its audio-buffer deadline. Clears after 10 seconds, or immediately when sound stops.");
        Check(c.CheckEmulateSoundCanvasLCD, draft.ShowScope, x => draft.ShowScope = x);
        Check(c.CheckUnmuteAllMIDIChannels, draft.ClearMute, x => draft.ClearMute = x);
        Check(c.CheckDisableAllOverrides, draft.ClearOverrides, x => draft.ClearOverrides = x);
        Check(c.CheckStartPlayingImmediately, draft.AutoPlay, x => draft.AutoPlay = x);
        Combo(c.Combo20, new[] { "Default" }, 0, _ => { });
        Combo(c.Combo22, new[] { "English" }, 0, _ => { });
        Combo(c.Combo24, new[] { "None", "Sound + MIDI Channels", "MIDI Messages" }, owner.InternalView, owner.SelectInternalView);
    }
    void BuildParams(ParamsSettings c)
    {
        Check(c.CheckBendSensitivity, draft.Engine.PitchBend, v => E(o => o with { PitchBend = v })); Num(c.Num6, draft.Engine.BendRange, v => E(o => o with { BendRange = v }), 0, 24, 2);
        Check(c.CheckModulationDepth, draft.Engine.Modulation, v => E(o => o with { Modulation = v })); Num(c.Num9, draft.Engine.ModDepth, v => E(o => o with { ModDepth = v }), 0, 24, 2);
        Check(c.CheckModulationSpeed, draft.Engine.ModSpeedChanges, v => E(o => o with { ModSpeedChanges = v })); Num(c.Num12, draft.Engine.ModSpeed, v => E(o => o with { ModSpeed = v }), .1, 30, 2);
        Check(c.CheckAutoModulation, draft.Engine.AutoModChanges, v => E(o => o with { AutoModChanges = v }));
        Check(c.CheckSectionLoopPoints, draft.Engine.SectionLoop, v => E(o => o with { SectionLoop = v })); Check(c.CheckOnlyIfLoopIsTicked, draft.Engine.SectionRequiresLoop, v => E(o => o with { SectionRequiresLoop = v }));
        Check(c.CheckGlobalLoopPoints, draft.Engine.GlobalLoop, v => E(o => o with { GlobalLoop = v })); Check(c.CheckAlsoUseZUNS, draft.Engine.ZunLoops, v => E(o => o with { ZunLoops = v }));
        Num(c.Num20, draft.Engine.DefaultReverb, v => E(o => o with { DefaultReverb = (int)v }), 0, 127);   Num(c.Num23, draft.Engine.DefaultChorus, v => E(o => o with { DefaultChorus = (int)v }), 0, 127);
        Check(c.CheckAttackTime, draft.Engine.AttackChanges, v => E(o => o with { AttackChanges = v })); Check(c.CheckDecayTime, draft.Engine.DecayChanges, v => E(o => o with { DecayChanges = v })); Check(c.CheckReleaseTime, draft.Engine.ReleaseChanges, v => E(o => o with { ReleaseChanges = v })); Check(c.CheckPortamento, draft.Engine.Portamento, v => E(o => o with { Portamento = v }));
        Check(c.Check30, draft.Engine.MasterTuning, v => E(x => x with { MasterTuning = v }));
        Check(c.Check32, draft.Engine.Tuning, v => E(x => x with { Tuning = v }));
        Check(c.Check34, draft.Engine.ScaleTuning, v => E(x => x with { ScaleTuning = v }));
        Check(c.Check36, draft.Engine.SingleTuning, v => E(x => x with { SingleTuning = v }));
        Check(c.Check38, draft.Engine.BulkTuning, v => E(x => x with { BulkTuning = v }));
        Check(c.CheckScaleSmallBendsExponential, draft.Engine.ExponentialBend, v => E(o => o with { ExponentialBend = v }));
        Btn(c.BtnUpdatePlayback, () => Commit());
        Btn(c.BtnStandardDefaults, () => { E(o => o with { PitchBend = true, Modulation = true, ModSpeedChanges = true, AutoModChanges = true, AttackChanges = true, DecayChanges = true, ReleaseChanges = true, ZunLoops = false, BendRange = 2, ModDepth = 1, ModSpeed = 6, SectionLoop = true, GlobalLoop = true, SectionRequiresLoop = true, Tuning = true, MasterTuning = true, ScaleTuning = true, SingleTuning = true, BulkTuning = true, DefaultReverb = 32, DefaultChorus = 0, ExponentialBend = false }); var fresh = new ParamsSettings(); ParamsHost.Content = fresh; BuildParams(fresh); Commit(); });
    }
    void BuildMod(ModSettings c)
    {
        modPreview = c.PreviewPlot;
        animate = Check(c.CheckAnimate, true, v => { phase = 0; Preview(); });
        Check(c.CheckMixWithShape2, draft.Engine.ModShape2Enabled, v => { phase = 0; E(o => o with { ModShape2Enabled = v }); Preview(); });
        Radio(c.RadioHalfSine, draft.Engine.ModShape1 == 5, () => { phase = 0; E(o => o with { ModShape1 = 5 }); Preview(); });
        Radio(c.RadioHalfSine10, draft.Engine.ModShape2 == 5, () => { phase = 0; E(o => o with { ModShape2 = 5 }); Preview(); });
        Radio(c.RadioSine, draft.Engine.ModShape1 == 0, () => { phase = 0; E(o => o with { ModShape1 = 0 }); Preview(); });
        Radio(c.RadioSine12, draft.Engine.ModShape2 == 0, () => { phase = 0; E(o => o with { ModShape2 = 0 }); Preview(); });
        Radio(c.RadioSquare, draft.Engine.ModShape1 == 1, () => { phase = 0; E(o => o with { ModShape1 = 1 }); Preview(); });
        Radio(c.RadioSquare14, draft.Engine.ModShape2 == 1, () => { phase = 0; E(o => o with { ModShape2 = 1 }); Preview(); });
        Radio(c.RadioTriangleUp, draft.Engine.ModShape1 == 2, () => { phase = 0; E(o => o with { ModShape1 = 2 }); Preview(); });
        Radio(c.RadioTriangleUp16, draft.Engine.ModShape2 == 2, () => { phase = 0; E(o => o with { ModShape2 = 2 }); Preview(); });
        Radio(c.RadioTriangleDown, draft.Engine.ModShape1 == 3, () => { phase = 0; E(o => o with { ModShape1 = 3 }); Preview(); });
        Radio(c.RadioTriangleDown18, draft.Engine.ModShape2 == 3, () => { phase = 0; E(o => o with { ModShape2 = 3 }); Preview(); });
        Radio(c.RadioSawtooth, draft.Engine.ModShape1 == 4, () => { phase = 0; E(o => o with { ModShape1 = 4 }); Preview(); });
        Radio(c.RadioSawtooth20, draft.Engine.ModShape2 == 4, () => { phase = 0; E(o => o with { ModShape2 = 4 }); Preview(); });
        var mix = Slide(c.Slide22, 0, 1, draft.Engine.ModMix, v => E(o => o with { ModMix = v })); Btn(c.Btn1, () => { mix.Value = 0; Changed(); }); Btn(c.BtnV, () => { mix.Value = .5; Changed(); }); Btn(c.Btn2, () => { mix.Value = 1; Changed(); });
        var offset = Slide(c.Slide27, 0, 1, draft.Engine.ModOffset, v => E(o => o with { ModOffset = v })); Btn(c.Btn, () => { offset.Value = 0; Changed(); }); Btn(c.Btn29, () => { offset.Value = .5; Changed(); }); Preview();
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
    void BuildInput(InputSettings c)
    {
        var list = Devices(true); string selected = draft.InputDevice; ComboBox? activeCombo = null; var enable = Check(c.CheckEnableLiveMIDIInput, selected != "Disabled", v => { draft.InputDevice = v ? (activeCombo?.SelectedItem as string ?? list.FirstOrDefault() ?? "Disabled") : "Disabled"; });
        var combo = Combo(c.Combo4, list, Array.IndexOf(list, selected), i => { if (enable.IsChecked == true) draft.InputDevice = list[i]; });
        activeCombo = combo; if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0;
        Btn(c.BtnRefresh, () => { list = Devices(true); combo.ItemsSource = list; combo.SelectedIndex = Array.IndexOf(list, draft.InputDevice); if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0; });
        var curve = c.VelocityPlot; void Curve(double v) => curve.Update(Enumerable.Range(0, 128).Select(i => (float)(Math.Pow(i / 127.0, Math.Pow(4, 1 - 2 * v)) * 2 - 1)).ToArray());
        Check(c.CheckUseCustomNoteVelocityCurve, draft.CustomVelocity, v => draft.CustomVelocity = v); Slide(c.Slide7, 0, 1, draft.VelocityCurve, v => { draft.VelocityCurve = v; Curve(v); }, 8); Curve(draft.VelocityCurve);
        Check(c.CheckUseCustomMIDIChannelMap, draft.CustomMap, v => draft.CustomMap = v);
        c.MapHost.SetMap(draft.ChannelMap);
        c.MapHost.Changed += Changed;
    }
    void BuildOutput(OutputSettings c)
    {
        var list = Devices(false); ComboBox? activeCombo = null; var enable = Check(c.CheckEnableMIDIOutput, draft.OutputDevice != "Disabled", v => draft.OutputDevice = v ? (activeCombo?.SelectedItem as string ?? list.FirstOrDefault() ?? "Disabled") : "Disabled");
        var combo = Combo(c.Combo4, list, Array.IndexOf(list, draft.OutputDevice), i => { if (enable.IsChecked == true) draft.OutputDevice = list[i]; }); activeCombo = combo; if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0;
        Btn(c.BtnRefresh, () => { list = Devices(false); combo.ItemsSource = list; combo.SelectedIndex = Array.IndexOf(list, draft.OutputDevice); if (combo.SelectedIndex < 0 && list.Length > 0) combo.SelectedIndex = 0; });
        Check(c.CheckSendFilePlayback, draft.SendFile, v => draft.SendFile = v); Check(c.CheckEchoLiveMIDIInput, draft.EchoInput, v => draft.EchoInput = v); Check(c.CheckSendSysExMessages, draft.SendSysEx, v => draft.SendSysEx = v); Check(c.CheckSendResetAtStartOfPlayback, draft.ResetAtStart, v => draft.ResetAtStart = v);
        Combo(c.Combo10, new[] { "GM1 Reset", "GM2 Reset", "GS Reset", "XG Reset" }, draft.ResetType, i => draft.ResetType = i);
    }
    void BuildSpeaker(SpeakerSettings c)
    {
        c.Attach(() => owner.HardwareActive, draft.Backend == 1, enabled =>
        {
            int previous = draft.Backend;
            draft.Backend = enabled ? 1 : 0;
            if (Commit()) return true;
            draft.Backend = previous;
            return false;
        });
        Closed += (_, _) => c.StopChecks();
        Num(c.Num6, draft.Cycle, v => draft.Cycle = (int)v, 0, 500);
        Num(c.Num9, draft.Slice, v => draft.Slice = (int)v, 1, 100);
        Num(c.Num12, draft.MinWaveCycles, v => draft.MinWaveCycles = (int)v, 0, 20);
        string[] pitch = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }; var notes = Enumerable.Range(12, 84).ToArray(); double Hz(int n) => PitMath.LowestNoteHz(n); int idx = Enumerable.Range(0, notes.Length).MinBy(i => Math.Abs(Hz(notes[i]) - draft.Minimum));
        string NoteInfo(int n) => $"(Note {n})  ({Hz(n):F1} Hz)";
        var note = SetLabelText(c.Label15, NoteInfo(notes[idx])); Combo(c.Combo16, notes.Select(n => $"{pitch[n % 12]} {n / 12}"), idx, i => { draft.Minimum = Hz(notes[i]); SetLabelText(note, NoteInfo(notes[i])); });
        var cut = SetLabelText(c.Label18, $"{draft.Cutoff * 100:0} %"); Slide(c.Slide19, 0, 1, draft.Cutoff, v => { draft.Cutoff = v; SetLabelText(cut, $"{v * 100:0} %"); });
        Check(c.CheckDecayOfVolumeEnvelope, draft.Engine.SpeakerEnvelope, v => E(o => o with { SpeakerEnvelope = v })); Check(c.CheckMIDIChannelExpression, draft.Engine.SpeakerExpression, v => E(o => o with { SpeakerExpression = v })); Check(c.CheckMIDIChannelVolume, draft.Engine.SpeakerVolume, v => E(o => o with { SpeakerVolume = v }));
    }
    internal void UpdateMotorRoutes(MotorConfig value) => draft.Motors = draft.Motors with
    {
        Dc0 = value.Dc0,
        Dc1 = value.Dc1,
        Step0 = value.Step0,
        Step1 = value.Step1
    };
    void BuildArduino(ArduinoSettings c)
    {
        var output = owner.Motors;
        int motor = 0, speed = 0;
        bool testing = false;
        MotorCalibration Point() => motor == 0 ? draft.Motors.A : draft.Motors.B;
        var slider = Slide(c.Slide5, 0, 511, 0, null, 80);
        slider.IsSnapToTickEnabled = false; slider.SmallChange = 1;
        var button = Btn(c.BtnCalibrate, () => { });
        var selector = Combo(c.Combo7, new[] { "0", "1" }, 0, i => { });
        c.LabelLowerSyncPoint.FontWeight = FontWeights.Bold;
        c.LabelCurrentCalculated.FontWeight = FontWeights.Bold;
        c.LabelUpperSyncPoint.FontWeight = FontWeights.Bold;
        var low = Num(c.Num13, 0, null);
        var high = Num(c.Num14, 0, null);
        var now = Num(c.Num15, 0, null);
        var freq = Num(c.Num16, 0, null);
        Button setLow = null!, setHigh = null!;
        TextBox lowHz = null!, highHz = null!;
        lowHz = Num(c.Num17, Point().LowHz, v => Save(Point() with { LowHz = (int)v }), 1, 20000);
        highHz = Num(c.Num18, Point().HighHz, v => Save(Point() with { HighHz = (int)v }), 1, 20000);
        setLow = Btn(c.BtnSet, () => Save(Point() with { Low = speed }));
        setHigh = Btn(c.BtnSet20, () => Save(Point() with { High = speed }));
        var ports = System.IO.Ports.SerialPort.GetPortNames();
        var port = Combo(c.Combo22, ports, Math.Max(0, Array.IndexOf(ports, draft.Motors.Port)), i => { });
        Btn(c.BtnRefresh, () => { port.ItemsSource = System.IO.Ports.SerialPort.GetPortNames(); port.SelectedIndex = 0; });
        var connect = Btn(c.BtnConnect, () => {
            if (output.Active) { testing = false; slider.Value = 0; Refresh(); output.Disconnect(); }
            else if (port.SelectedItem is string name)
            {
                draft.Motors = draft.Motors with { Port = name }; dirty = true;
                if (Commit()) output.Connect(owner.Synth, name);
            }
            else Message("Select the serial port for the BaWaMI Arduino sketch.");
        });
        var status = c.Label25; status.TextWrapping = TextWrapping.Wrap; status.TextTrimming = TextTrimming.CharacterEllipsis;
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
public sealed class ChannelMap : FrameworkElement
{
    int[] map = Enumerable.Range(0, 16).ToArray();
    public ImageSource? Artwork { get; set; }
    public event Action? Changed;

    internal void SetMap(int[] routing)
    {
        map = routing;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        int x = (int)Math.Floor((p.X / ActualWidth * 149 - 21) / 8);
        int y = (int)Math.Floor((p.Y / ActualHeight * 149 - 21) / 8);
        if (x < 0 || x >= Math.Min(16, map.Length) || y < 0 || y >= 16) return;
        map[x] = y;
        InvalidateVisual();
        Changed?.Invoke();
    }

    protected override void OnRender(DrawingContext d)
    {
        d.DrawImage(Artwork, new Rect(0, 0, ActualWidth, ActualHeight));
        double sx = ActualWidth / 149, sy = ActualHeight / 149;
        for (int i = 0; i < Math.Min(16, map.Length); i++)
            if (map[i] >= 0 && map[i] < 16)
                d.DrawRectangle(Brushes.White, null, new Rect((22 + i * 8) * sx, (22 + map[i] * 8) * sy, 7 * sx, 7 * sy));
    }
}
