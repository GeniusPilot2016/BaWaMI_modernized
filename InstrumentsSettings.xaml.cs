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
        var answer = MessageBox.Show(Window.GetWindow(this), $"Save changes to {current}?",
            "Instrument editor", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && SaveChanges());
    }

    internal bool Reload()
    {
        if (synth == null || !ConfirmChanges()) return false;
        try { synth.ReloadPresets(); Populate(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Reload instruments");
            return false;
        }
    }

    // Show the inherited values as well as the edited ones, even for bank variations.
    void LoadInstrument(InstrumentChoice choice)
    {
        if (synth == null) return;
        current = choice;
        var factory = synth.OriginalInstrument(choice);
        var active = synth.InstrumentValues(choice);
        var rows = new List<Parameter>();
        void Add(int group, string key, string label, string range, params string[] options)
        {
            if (factory.TryGetValue(key, out double original))
                rows.Add(new Parameter(group, key, label, range, options, original, active[key], UpdateStatus));
        }
        Add(0,"OscWave","Waveform","Base oscillator shape","Sine","Square","Triangle up","Triangle down","Sawtooth","Noise");
        Add(0,"VolBoost","Volume gain","Greater than 0, up to 32");
        Add(0,"NoiseBaseFreq","Noise base (Hz)","0 or 50 to 1000000 Hz");
        Add(0,"DistLevel","Distortion","0 to 1");
        Add(0,"DistAfterVol","Post-distortion gain","Greater than 0, up to 32");
        Add(1,"AttackStart","Attack start","0 to 1");
        Add(1,"AttackSpeed","Attack speed","Greater than 0, up to 32");
        Add(1,"AttackIsLin","Attack curve","Envelope rise","Exponential","Linear");
        Add(1,"DecayStyle","Decay curve","Envelope decay","Exponential","Linear","To sustain");
        Add(1,"DecaySpeed","Decay speed","0 to 1");
        Add(1,"SustainLevel","Sustain level","0 to 1");
        Add(1,"ReleaseIsLin","Release curve","Envelope release","Exponential","Linear");
        Add(1,"ReleaseSpeed","Release speed","0 to 1");
        Add(2,"LPUsing","Low-pass filter","Filter switch","Off","On");
        Add(2,"LPEnvLink","Follow envelope","Link cutoff to volume","Off","On");
        Add(2,"LPFreqMin","Min cutoff (Hz)","−22050 to 22050");
        Add(2,"LPFreqMax","Max cutoff (Hz)","−22050 to 22050");
        Add(2,"LPFreqNote","Note tracking","−32 to 32");
        Add(2,"LPResonance","Resonance","0.5 to 8");
        Add(2,"LPVelRatio","Velocity ratio","0 to 1");
        Add(2,"LPVelCurve","Velocity curve","0 to 16");
        Add(3,"ModToFreq","Pitch modulation","0 to 32");
        Add(3,"ModToVol","Volume modulation","0 to 1");
        Add(3,"ModAutoDepth","Auto depth","0 to 32");
        Add(3,"ModAutoDelay","Auto delay (s)","0 to 3600 seconds");
        Add(4,"MultiNote1","Oscillator 2 ratio","0 disables this oscillator. Maximum 32.");
        Add(4,"MultiVol1","Oscillator 2 level","0 to 1");
        Add(4,"MultiNote2","Oscillator 3 ratio","0 disables this oscillator. Maximum 32.");
        Add(4,"MultiVol2","Oscillator 3 level","0 to 1");
        fields = rows.ToArray();
        ShowSection();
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
            dirty ? "Unsaved changes" : Restore.IsEnabled ? "Custom preset" : "Original preset";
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
            Status.Text = "Saved. New notes use this sound.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Could not save instrument");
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
        public string Label => label;
        public string Range => range;
        public string Hint => $"{key} — {range}";
        public string ResetHint => $"Restore {label} to {(original >= 0 && original < options.Length ? options[(int)original] : original.ToString())}";
        public string[] Options => options;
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
