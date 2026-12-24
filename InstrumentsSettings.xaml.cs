using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bawami.Engine;

namespace Bawami;

public partial class InstrumentsSettings : UserControl
{
    Synth? synth;
    InstrumentChoice? current;
    Parameter[] fields = Array.Empty<Parameter>();
    bool switching;

    public InstrumentsSettings()
    {
        InitializeComponent();
        Section.SelectionChanged += (_, _) => ShowSection();
        Instrument.SelectionChanged += SelectInstrument;
    }

    internal void Attach(Synth source, Action openLibrary)
    {
        synth = source;
        Library.Click += (_, _) => openLibrary();
        Populate();
    }

    void Populate()
    {
        if (synth == null) return;
        var items = synth.Instruments();
        switching = true;
        try
        {
            Instrument.ItemsSource = items;
            Instrument.SelectedItem = items.FirstOrDefault(i => current != null &&
                (i.Program, i.Msb, i.Lsb) == (current.Program, current.Msb, current.Lsb)) ?? items.First();
        }
        finally { switching = false; }
        LoadInstrument((InstrumentChoice)Instrument.SelectedItem);
    }

    void SelectInstrument(object sender, SelectionChangedEventArgs e)
    {
        if (switching || Instrument.SelectedItem is not InstrumentChoice next || next == current) return;
        if (ConfirmChanges()) LoadInstrument(next);
        else
        {
            switching = true;
            try { Instrument.SelectedItem = current; }
            finally { switching = false; }
        }
    }

    // If the user has spent some time making a lovely sound, ask before throwing the edits away.
    internal bool ConfirmChanges()
    {
        if (!fields.Any(f => f.Dirty)) return true;
        var answer = MessageBox.Show(Window.GetWindow(this), $"{Localization.T("Save changes to")} {Localization.T(current?.Name ?? "")}?",
            Localization.T("Instrument editor"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && SaveChanges());
    }

    internal bool Reload()
    {
        if (synth == null || !ConfirmChanges()) return false;
        try { synth.ReloadPresets(); Populate(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this), Localization.T(ex.Message), Localization.T("Reload instruments"));
            return false;
        }
    }

    // Show the inherited values as well as the edited ones, even for bank variations.
    internal static string ParameterName(string key) => key switch
    {
        "OscWave" => "Waveform",
        "VolBoost" => "Volume gain",
        "NoiseBaseFreq" => "Noise base (Hz)",
        "DistLevel" => "Distortion",
        "DistAfterVol" => "Post-distortion gain",
        "AttackStart" => "Attack start",
        "AttackSpeed" => "Attack speed",
        "AttackIsLin" => "Attack curve",
        "DecayStyle" => "Decay curve",
        "DecaySpeed" => "Decay speed",
        "SustainLevel" => "Sustain level",
        "ReleaseIsLin" => "Release curve",
        "ReleaseSpeed" => "Release speed",
        "LPUsing" => "Low-pass filter",
        "LPEnvLink" => "Follow envelope",
        "LPFreqMin" => "Min cutoff (Hz)",
        "LPFreqMax" => "Max cutoff (Hz)",
        "LPFreqNote" => "Note tracking",
        "LPResonance" => "Resonance",
        "LPVelRatio" => "Velocity ratio",
        "LPVelCurve" => "Velocity curve",
        "ModToFreq" => "Pitch modulation",
        "ModToVol" => "Volume modulation",
        "ModAutoDepth" => "Auto depth",
        "ModAutoDelay" => "Auto delay (s)",
        "MultiNote1" => "Oscillator 2 ratio",
        "MultiVol1" => "Oscillator 2 level",
        "MultiNote2" => "Oscillator 3 ratio",
        "MultiVol2" => "Oscillator 3 level",
        _ => key
    };

    void LoadInstrument(InstrumentChoice choice)
    {
        if (synth == null) return;
        current = choice;
        var factory = synth.OriginalInstrument(choice);
        var active = synth.InstrumentValues(choice);
        var rows = new List<Parameter>();
        void Add(int group, string key, string range, params string[] options)
        {
            if (factory.TryGetValue(key, out double original))
                rows.Add(new Parameter(group, key, ParameterName(key), range, options, original, active[key], UpdateStatus));
        }
        Add(0,"OscWave","Base oscillator shape","Sine","Square","Triangle up","Triangle down","Sawtooth","Noise");
        Add(0,"VolBoost","Greater than 0, up to 32");
        Add(0,"NoiseBaseFreq","0 or 50 to 1000000 Hz");
        Add(0,"DistLevel","0 to 1");
        Add(0,"DistAfterVol","Greater than 0, up to 32");
        Add(1,"AttackStart","0 to 1");
        Add(1,"AttackSpeed","Greater than 0, up to 32");
        Add(1,"AttackIsLin","Envelope rise","Exponential","Linear");
        Add(1,"DecayStyle","Envelope decay","Exponential","Linear","To sustain");
        Add(1,"DecaySpeed","0 to 1");
        Add(1,"SustainLevel","0 to 1");
        Add(1,"ReleaseIsLin","Envelope release","Exponential","Linear");
        Add(1,"ReleaseSpeed","0 to 1");
        Add(2,"LPUsing","Filter switch","Off","On");
        Add(2,"LPEnvLink","Link cutoff to volume","Off","On");
        Add(2,"LPFreqMin","−22050 to 22050");
        Add(2,"LPFreqMax","−22050 to 22050");
        Add(2,"LPFreqNote","−32 to 32");
        Add(2,"LPResonance","0.5 to 8");
        Add(2,"LPVelRatio","0 to 1");
        Add(2,"LPVelCurve","0 to 16");
        Add(3,"ModToFreq","0 to 32");
        Add(3,"ModToVol","0 to 1");
        Add(3,"ModAutoDepth","0 to 32");
        Add(3,"ModAutoDelay","0 to 3600 seconds");
        Add(4,"MultiNote1","0 disables this oscillator. Maximum 32.");
        Add(4,"MultiVol1","0 to 1");
        Add(4,"MultiNote2","0 disables this oscillator. Maximum 32.");
        Add(4,"MultiVol2","0 to 1");
        fields = rows.ToArray();
        ShowSection();
    }

    internal void RefreshLanguage()
    {
        // Refresh presentation only. Re-reading the preset would lose pending edits.
        switching = true;
        try
        {
            var selected = Instrument.SelectedItem;
            Instrument.Items.Refresh();
            Instrument.SelectedItem = selected;
            foreach (var field in fields) field.RefreshLanguage();
            UpdateStatus();
        }
        finally { switching = false; }
    }

    void ShowSection()
    {
        Parameters.ItemsSource = fields.Where(f => f.Group == Section.SelectedIndex).ToArray();
        UpdateStatus();
    }

    void UpdateStatus()
    {
        var invalid = fields.FirstOrDefault(f => !f.Valid);
        bool dirty = fields.Any(f => f.Dirty);
        Save.IsEnabled = dirty && invalid == null;
        Revert.IsEnabled = dirty;
        Restore.IsEnabled = fields.Any(f => f.Modified);
        Status.Foreground = invalid == null ? Brushes.Black : Brushes.Firebrick;
        Status.Text = invalid != null ? $"{invalid.Label} — {invalid.Range}" :
            Localization.T(dirty ? "Unsaved changes" : Restore.IsEnabled ? "Custom preset" : "Original preset");
    }

    bool SaveChanges()
    {
        if (current == null || synth == null) return false;
        var invalid = fields.FirstOrDefault(f => !f.Valid);
        if (invalid != null) { Section.SelectedIndex = invalid.Group; return false; }
        try
        {
            synth.SaveInstrument(current, fields.Where(f => f.Modified).ToDictionary(f => f.Key, f => f.Value));
            LoadInstrument(current);
            Status.Text = Localization.T("Saved. New notes use this sound.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(Window.GetWindow(this), Localization.T(ex.Message), Localization.T("Could not save instrument"));
            return false;
        }
    }

    void SaveClicked(object sender, RoutedEventArgs e) => SaveChanges();
    void RevertClicked(object sender, RoutedEventArgs e) { if (current != null) LoadInstrument(current); }
    void RestoreClicked(object sender, RoutedEventArgs e) { foreach (var field in fields) field.Reset(); }
    void ResetOne(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Parameter field }) field.Reset();
    }

    sealed class Parameter(int group, string key, string label, string range, string[] options,
        double original, double saved, Action changed) : INotifyPropertyChanged
    {
        string text = saved.ToString("R", CultureInfo.CurrentCulture);
        public int Group => group;
        public string Key => key;
        public string Label => Localization.T(label);
        public string Range => Localization.T(range);
        public string Hint => (SettingsHelp.Text("instrument." + key) ?? "") + "\n\n" + Range;
        public string ResetHint => (SettingsHelp.Text("editorResetOne") ?? "") + "\n\n" +
            (original >= 0 && original < options.Length ? Localization.T(options[(int)original]) : original.ToString(CultureInfo.CurrentCulture));
        public string[] Options => options.Select(Localization.T).ToArray();
        public void RefreshLanguage()
        {
            foreach (var name in new[] { nameof(Label), nameof(Hint), nameof(ResetHint), nameof(Options), nameof(Index) })
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        public Visibility NumericVisibility => options.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ChoiceVisibility => options.Length != 0 ? Visibility.Visible : Visibility.Collapsed;
        public double Value => InstrumentEdits.TryNumber(text, out double v) ? v : double.NaN;
        public bool Valid => InstrumentEdits.IsValid(key,Value);
        public bool Dirty => Value != saved;
        public bool Modified => Value != original;
        public Brush Ink => Modified ? Brushes.DarkBlue : Brushes.Black;
        public Brush Fill => Valid ? Brushes.White : Brushes.MistyRose;
        public event PropertyChangedEventHandler? PropertyChanged;
        public int Index
        {
            get => options.Length == 0 ? -1 : (int)Value;
            set { if (value >= 0 && value < options.Length) Text = value.ToString(); }
        }
        public string Text
        {
            get => text;
            set
            {
                if (text == value) return;
                text = value;
                foreach (string name in new[] { nameof(Text), nameof(Index), nameof(Modified), nameof(Ink), nameof(Fill) })
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                changed();
            }
        }
        public void Reset() => Text = original.ToString("R", CultureInfo.CurrentCulture);
    }
}
