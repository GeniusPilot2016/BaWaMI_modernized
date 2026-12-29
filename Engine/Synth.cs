using NAudio.Wave;
using System.Collections.ObjectModel;
namespace Bawami.Engine;

public record ChannelView(int Number, string Instrument, int Volume, int Pan, int Active, bool Muted, int Expression, int Bend, int Mod, int Reverb, int Chorus, bool Drum, double Level, ChannelOverride Override, float[] Waveform, double[] NoteLevels, int Aftertouch, double BendSemitones, double ModulationSemitones, int Program = 0, bool Sustain = false,
    double Sensitivity = 2, int Glide = 40, bool Sliding = false, int Attack = 64, int Decay = 64, int Release = 64,
    int Depth = 64, int Speed = 64, int Delay = 64, int Cut = 64, int Resonance = 0, bool RandomPan = false);
public sealed partial class Synth : ISampleProvider
{
    public const int Rate = 44100;
    // MIDI channels are zero-indexed internally. Channel 10 defaults to drums.
    internal const int PercussionChannel = 9;
    public event Action<MidiMessage>? MessagePlayed;
    public event Action? PlaybackEnded;
    readonly object sync = new();
    Presets presets = new();
    readonly Random random = new(134);
    readonly CanvasLcd lcd = new();
    // Live MIDI can update the LCD even when the song clock is stopped.
    static double LcdTime => Environment.TickCount64 / 1000.0;
    public (string, bool[,]?) Lcd() { lock (sync) return lcd.View(LcdTime, options.Safety); }
    sealed class Channel
    {
        public bool? Rhythm;
        public bool RandomPan;
        public int ModFrequency = 10, ModAmplitude;
        public double[]? Scale;
        public bool BankSelected;
        public int Program, Msb, Lsb, Volume = 127, Pan = 64, Expression = 127, Bend = 8192, Mod, Reverb = 32, Chorus, Aftertouch, RpnMsb = 127, RpnLsb = 127, DataMsb = 2, DataLsb, BendSemitones = int.MinValue; public double CoarseTune, FineTune, BendCents;
        public int NrpnMsb = 127, NrpnLsb = 127, VibratoRate = 64, VibratoDepth = 64, VibratoDelay = 64, AttackTime = 64, DecayTime = 64, ReleaseTime = 64;
        public int Cut = 64, Resonance;
        double b0, b1, b2, a1, a2, z1, z2, tone1, tone2, left1, left2, right1, right2;
        public void SetFilter(int cut, int resonance)
        {
            Cut = cut; Resonance = resonance;
            if (cut >= 64) { z1 = z2 = tone1 = tone2 = left1 = left2 = right1 = right2 = 0; return; }
            double hz = 400 * Math.Pow(11000.0 / 400, cut / 63.0);
            double q = .5 + 2 * Math.Max(0, resonance - 64) / 63.0;
            double w = 2 * Math.PI * hz / Rate, cos = Math.Cos(w), alpha = Math.Sin(w) / (2 * q);
            b0 = b2 = (1 - cos) / (2 * (1 + alpha)); b1 = 2 * b0;
            a1 = -2 * cos / (1 + alpha); a2 = (1 - alpha) / (1 + alpha);
        }
        public double Filter(double input) => Filter(input, ref z1, ref z2);
        public double FilterRight(double input) => Filter(input, ref tone1, ref tone2);
        public void FilterDrums(ref double left, ref double right)
        {
            left = Filter(left, ref left1, ref left2);
            right = Filter(right, ref right1, ref right2);
        }
        double Filter(double input, ref double z1, ref double z2)
        {
            double output = b0 * input + z1;
            z1 = b1 * input - a1 * output + z2; z2 = b2 * input - a2 * output;
            if (Math.Abs(z1) + Math.Abs(z2) < 1e-12) z1 = z2 = 0;
            return output;
        }
        public bool Sustain, Muted, Mono, Portamento; public int PortamentoTime = 40, LastNote = -1;
    }
    sealed class Voice
    {
        public int NotePan = -1;
        public double NoteLeft, NoteRight;
        public int Channel, Note, Velocity, PitchNote, Slot, StartNote = -1; public double Detune, PortaDuration, FrequencyMultiplier = 1;
        public bool Released, Held, Drum, Attacking, Secondary, FadingOut;
        public DrumSound Sound;
        public bool RetroHit;
        public int DrumKey = -1, SpeakerKey = -1;
        public double StrikeHz;

        public double Env, Phase, Phase1, Phase2, Age, Filter, Noise, NoisePhase, ReleaseAge, StealGain = 1, MeterLevel, MeterEnergy;
        public bool MeterCaptured;
        public int StealFrames;
        public required Dictionary<string, double> P;
        public double Get(string k, double fallback = 0) => P.GetValueOrDefault(k, fallback);
        // Cache static instrument parameters at note-on, not 44,100 times/s.
        public double AttackFactor, DecayFactor, ReleaseFactor, Sustain, Boost, NoiseBase, ModPitch, ModVolume, AutoDepth, AutoDelay;
        public double FilterMin, FilterMax, FilterTrack, FilterVelocity, FilterQ, Distortion, DistAfter;
        public double CutoffHz, CachedHz, Tremolo = 1, B0, B1, B2, A1, A2, Z1, Z2, HeldSample;
        public bool SampleInitialized;
        public bool AttackLinear, ReleaseLinear, UseFilter, FilterEnvelope;
        public int Wave, DecayStyle;
        public void Prepare()
        {
            AttackLinear = Get("AttackIsLin", 1) == 1; ReleaseLinear = Get("ReleaseIsLin") == 1;
            DecayStyle = (int)Get("DecayStyle"); Sustain = Math.Clamp(Get("SustainLevel", .9), 0, 1);
            UpdateEnvelopeTiming(64, 64, 64);
            Wave = (int)Get("OscWave", 1); Boost = Get("VolBoost", 1); NoiseBase = Get("NoiseBaseFreq");
            ModPitch = Get("ModToFreq", 1); ModVolume = Get("ModToVol"); AutoDepth = Get("ModAutoDepth"); AutoDelay = Get("ModAutoDelay", .31);
            UseFilter = Get("LPUsing") != 0; FilterEnvelope = Get("LPEnvLink") != 0; FilterMin = Get("LPFreqMin", 50); FilterMax = Get("LPFreqMax", 2000); FilterTrack = Get("LPFreqNote"); FilterQ = Math.Clamp(Get("LPResonance", .5), .5, 8);
            FilterVelocity = 1 - Get("LPVelRatio") * (1 - Math.Pow(Velocity / 127.0, 1 + Get("LPVelCurve") * .5));
            Distortion = Math.Clamp(Get("DistLevel"), 0, 1); DistAfter = Get("DistAfterVol", 1);
        }
        public void UpdateEnvelopeTiming(int attack, int decay, int release)
        {
            const double dt = 1000.0 / Rate;
            static double TimeScale(int value) => Math.Pow(2, (value - 64) / 16.0);
            double a = Get("AttackSpeed", 1), d = Get("DecaySpeed", .9975), r = Get("ReleaseSpeed", .975);
            double at = dt / TimeScale(attack), de = dt / TimeScale(decay), re = dt / TimeScale(release);
            AttackFactor = attack == 0 ? (AttackLinear ? 1 : 100000) : AttackLinear ? a * at : Math.Pow(Math.Max(a, 1), at);
            DecayFactor = decay == 0 ? (DecayStyle == 1 ? 1 : 0) : DecayStyle == 1 ? d * de : Math.Pow(Math.Clamp(DecayStyle == 2 ? 1 - d : d, 0, 1), de);
            ReleaseFactor = release == 0 ? (ReleaseLinear ? 1 : 0) : ReleaseLinear ? Math.Max(1.0 / (Rate * 20), r * re) : Math.Pow(Math.Clamp(r, 0, .999999), re);
        }
    }
    Channel[] channels = Enumerable.Range(0, 16).Select(_ => new Channel()).ToArray();
    readonly List<Voice> voices = new();
    ChannelOverride[] overrides = Enumerable.Range(0, 16).Select(_ => new ChannelOverride()).ToArray();
    readonly AudioSafety protection = new();
    EngineOptions options = new();
    readonly float[,] channelScope = new float[16, 128];
    readonly double[] drumLeft = new double[16], drumRight = new double[16];
    readonly double[] percussionGain = new double[16];
    // The drum generator already has its own envelope and strike level.
    // A separate mix gain keeps filtered noise audible beside pitched voices.
    const double ToneMixGain = .18, PercussionMixGain = 1.0;
    uint drumSeed = 134;
    readonly double[] toneRight = new double[16], channelMix = new double[16], distortionLevels = new double[16], distortionAfter = new double[16];
    readonly double[] expressionGain = new double[16], volumeGain = new double[16], leftPan = new double[16], rightPan = new double[16], reverbGain = new double[16], chorusGain = new double[16];
    readonly double[] drumExpression = new double[16];
    int chorusDelay;
    void UpdateChannelMix()
    {
        for (int ch = 0; ch < 16; ch++)
        {
            expressionGain[ch] = Expression(ch) / 127.0;
            double volume = Volume(ch) / 127.0;
            volumeGain[ch] = volume * ToneMixGain;
            percussionGain[ch] = DrumGain(Volume(ch)) * PercussionMixGain;
            drumExpression[ch] = DrumGain(Expression(ch));
            double pan = Math.Clamp(.5 + (Pan(ch) / 127.0 - .5) * options.Stereo, 0, 1);
            leftPan[ch] = Math.Sqrt(1 - pan); rightPan[ch] = Math.Sqrt(pan);
            reverbGain[ch] = (overrides[ch].Reverb ?? channels[ch].Reverb) / 127.0;
            chorusGain[ch] = (overrides[ch].Chorus ?? channels[ch].Chorus) / 127.0;
        }
        chorusDelay = (int)(Rate * (.019 + .004 * Math.Sin(frame * 2 * Math.PI * .3 / Rate)));
    }
    int channelScopePos;
    int realtimeVoiceLimit = 256, realtimeLoadHigh, realtimeLoadLow;
    readonly double[] echoL = new double[Rate / 3], echoR = new double[Rate / 3], chorusL = new double[Rate / 25], chorusR = new double[Rate / 25];
    int effectPos, chorusPos;
    long lastEffectFrame = -1000000;
    public EngineOptions Options { get { lock (sync) return options; } set { lock (sync) options = value; } }
    public ChannelOverride[] Overrides() { lock (sync) return overrides.ToArray(); }
    public void SetOverride(int ch, ChannelOverride value)
    {
        lock (sync)
        {
            bool wasDrum = Drum(ch);
            overrides[ch] = value;
            if (wasDrum != Drum(ch)) voices.RemoveAll(v => v.Channel == ch);
        }
    }
    public void ClearOverrides()
    {
        lock (sync)
        {
            for (int ch = 0; ch < 16; ch++)
            {
                bool wasDrum = Drum(ch);
                overrides[ch] = new ChannelOverride();
                if (wasDrum != Drum(ch)) voices.RemoveAll(v => v.Channel == ch);
            }
        }
    }
    public void ClearMute() { lock (sync) foreach (var c in channels) c.Muted = false; }
    public InstrumentChoice[] Instruments() { lock (sync) return presets.Choices().ToArray(); }
    internal Dictionary<string, double> OriginalInstrument(InstrumentChoice choice)
    {
        lock (sync) return presets.Original(choice);
    }

    internal void SaveInstrument(InstrumentChoice choice, Dictionary<string, double> edits)
    {
        InstrumentEdits.Save(InstrumentEdits.Folder, choice, edits);
        // Existing voices finish with their original parameters. Only new notes use this patch.
        lock (sync) presets.ApplyEdits(choice, edits);
    }

    public void ReloadPresets() { var loaded = new Presets(); lock (sync) { voices.Clear(); presets = loaded; } }
    public Dictionary<string, double> InstrumentValues(InstrumentChoice choice) { lock (sync) return new(presets.Get(choice.Program, choice.Msb, choice.Lsb)); }
    public VoiceView[] VoiceSnapshot()
    {
        lock (sync) return voices.Where(v => !v.FadingOut).OrderBy(v => v.Slot).Select(v => {
            if (v.Sound.Position > 0)
            {
                return new VoiceView(v.Slot + 1, v.Channel + 1, v.Note, "Release", WaveName(v.Wave),
                    Math.Round(v.CachedHz), (int)Math.Clamp(AudibleLevel(v) * 100, 0, 100), v.Sound.Pan,
                    Math.Round(v.Sound.SampleRate), options.Filters ? v.CutoffHz : 0);
            }
            double nominal = 440 * v.FrequencyMultiplier * Math.Pow(2, (v.PitchNote - 69) / 12.0);
            double hz = Freq(v);
            return new VoiceView(v.Slot + 1, v.Channel + 1, v.Note,
                v.Drum || v.Released ? "Release" : v.Attacking ? "Attack" : v.Env <= v.Sustain + .001 ? "Sustain" : "Decay",
                WaveName(v.Wave), nominal, (int)Math.Clamp(AudibleLevel(v) * 100, 0, 100), v.NotePan >= 0 ? v.NotePan : Pan(v.Channel),
                Math.Round(Rate * hz / nominal), options.Filters && v.UseFilter ? v.CutoffHz : 0);
        }).ToArray();
    }
    static string WaveName(int wave) => wave switch { 0 => "Sine", 1 => "Square", 2 => "Tri Up", 3 => "Tri Dn", 4 => "Saw", 5 => "Noise", _ => "-" };
    Channel Effective(int i) { var c = channels[i]; var o = overrides[i]; return new Channel { Program = o.Program ?? c.Program, Msb = o.Msb ?? c.Msb, Lsb = o.Lsb ?? c.Lsb, Volume = o.Volume ?? c.Volume, Pan = o.Pan ?? c.Pan, Expression = o.Expression ?? c.Expression, Bend = c.Bend, Mod = o.Mod ?? c.Mod, Reverb = o.Reverb ?? c.Reverb, Chorus = o.Chorus ?? c.Chorus, Sustain = c.Sustain, Muted = c.Muted }; }
    readonly bool[] receiveDrumOff = new bool[128];
    bool Drum(int i)
    {
        var c = channels[i];
        // Explicit user overrides and GS/XG part modes take precedence.
        // Ordinary bank/program setup must not accidentally disable GM drums.
        return overrides[i].Drum ?? c.Rhythm ?? (i == PercussionChannel ||
            (c.BankSelected && c.Msb == 127 && (c.Lsb is 0 or 64)));
    }
    // Fast path: individual effective values avoid allocating a Channel in the audio callback.
    int Volume(int i) => overrides[i].Volume ?? channels[i].Volume;
    int Expression(int i) => overrides[i].Expression ?? channels[i].Expression;
    int Pan(int i) => overrides[i].Pan ?? channels[i].Pan;
    MidiSong? song;
    int cursor, lastSpeakerSlot = -1, globalCursor, sectionCursor = -1, sectionRemaining; double globalTime, sectionTime;
    long frame;
    bool playing, loop = true, paused;
    double gain = .88, speed = 1;
    double eventTime;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
    public bool HasPlaybackActivity { get { lock (sync) return !paused && (playing || voices.Count > 0); } }
    public (int Held, int Releasing, int Percussion) VoiceUsage()
    {
        lock (sync)
        {
            if (paused) return (0, 0, 0);
            int held = 0, releasing = 0, percussion = 0;
            foreach (var v in voices) { if (v.FadingOut) continue; if (v.Drum) percussion++; else if (v.Released) releasing++; else held++; }
            return (held, releasing, percussion);
        }
    }
    public int ActiveCount { get { lock (sync) return voices.Count(v => !v.FadingOut); } }
    // Dense files can keep the renderer above its real-time budget. Trim the
    // live voice ceiling gradually, then restore it after sustained headroom.
    // This keeps the output device fed instead of letting NAudio repeat a
    // stale buffer, which sounds like rapid clicks or digital tearing.
    internal void ObserveRealtimeLoad(double bufferUse)
    {
        int requested = Math.Clamp(options.Polyphony, 1, 256);
        int current = Volatile.Read(ref realtimeVoiceLimit);
        if (current > requested) { Volatile.Write(ref realtimeVoiceLimit, requested); current = requested; }
        int floor = Math.Min(requested, 6);
        if (bufferUse >= 1)
        {
            Volatile.Write(ref realtimeVoiceLimit, Math.Max(floor, current / 2));
            realtimeLoadHigh = realtimeLoadLow = 0;
            return;
        }
        if (bufferUse >= .82)
        {
            realtimeLoadLow = 0;
            if (++realtimeLoadHigh >= 2)
            {
                Volatile.Write(ref realtimeVoiceLimit, Math.Max(floor, (current * 3) / 4));
                realtimeLoadHigh = 0;
            }
        }
        else if (bufferUse < .52)
        {
            realtimeLoadHigh = 0;
            if (++realtimeLoadLow >= 8)
            {
                Volatile.Write(ref realtimeVoiceLimit, Math.Min(requested, current + 1));
                realtimeLoadLow = 0;
            }
        }
        else { realtimeLoadHigh = 0; realtimeLoadLow = 0; }
    }
    public double Progress { get { lock (sync) return song == null || song.Messages.Count == 0 ? 0 : cursor / (double)song.Messages.Count; } }
    public InstrumentChoice CurrentInstrument(int ch) { lock (sync) { var c = Effective(ch); return new(c.Program, c.Msb, c.Lsb, presets.Name(c.Program, c.Msb, c.Lsb)); } }
    // The original seek bar advances on MIDI messages. Keep the scheduler clock continuous.
    public double DisplayTime { get { lock (sync) return song == null || cursor == 0 ? 0 : song.Messages[cursor - 1].Time; } }
    public double Position { get { lock (sync) return eventTime; } }
    public double Duration { get { lock (sync) return song?.Duration ?? 0; } }
    public bool Playing { get { lock (sync) return playing; } }
    public double Gain { get { lock (sync) return gain; } set { lock (sync) gain = Math.Clamp(value, 0, 1); } }
    public double Speed { get { lock (sync) return speed; } set { lock (sync) speed = Math.Clamp(value, .25, 2); } }
    public bool Loop { get { lock (sync) return loop; } set { lock (sync) loop = value; } }
    public void Load(MidiSong s) { lock (sync) { song = s; Reset(); playing = false; } }
    void Reset()
    {
        Volatile.Write(ref realtimeVoiceLimit, Math.Clamp(options.Polyphony, 1, 256));
        realtimeLoadHigh = realtimeLoadLow = 0;
        var mute = channels.Select(c => c.Muted).ToArray();
        channels = Enumerable.Range(0, 16).Select(i => new Channel { Muted = mute[i], Reverb = options.DefaultReverb, Chorus = options.DefaultChorus }).ToArray();
        ResetTuning();
        protection.Reset(); drumSeed = 134; speakerNoiseSeed = 134; Array.Clear(receiveDrumOff); voices.Clear(); lastNoiseHit = null; lastSpeakerSlot = -1; drumUntil = 0; cursor = 0; globalCursor = 0; globalTime = 0; sectionCursor = -1; sectionRemaining = 0; frame = 0; lastEffectFrame = -1000000; eventTime = 0; paused = false; lcd.Reset(); Array.Clear(echoL); Array.Clear(echoR); Array.Clear(chorusL); Array.Clear(chorusR); Array.Clear(channelScope);
    }
    public void Play() { lock (sync) { if (song == null) return; if (eventTime >= song.Duration) Reset(); paused = false; playing = true; } }
    public void Pause() { lock (sync) { playing = false; paused = true; Array.Clear(channelScope); } }
    public void Stop() { lock (sync) { playing = false; Reset(); } }
    public void Panic() { lock (sync) { protection.Reset(); lastEffectFrame = -1000000; voices.Clear(); Array.Clear(echoL); Array.Clear(echoR); Array.Clear(chorusL); Array.Clear(chorusR); Array.Clear(channelScope); } }
    // Replay the controller/program history so that jumping into the middle does not change all the instruments.
    public void Seek(double seconds, CancellationToken cancellation=default)
    {
        lock (sync)
        {
            if (song == null) return;
            var was = playing; Reset(); seconds = Math.Clamp(seconds, 0, song.Duration);
            while (cursor < song.Messages.Count && song.Messages[cursor].Time < seconds) { var m = song.Messages[cursor++]; if ((m.Status & 0xF0) is not (0x80 or 0x90)) ApplyMessage(m); }
            lcd.Hide(); // Retain stored graphics without replaying old display commands.
            eventTime = seconds; playing = was && seconds < song.Duration;
        }
    }
    public void Mute(int channel, bool value) { lock (sync) { channels[channel].Muted = value; if (value) voices.RemoveAll(v => v.Channel == channel); } }
    public void Live(int status, int a, int b) { lock (sync) { if (paused) { voices.Clear(); paused = false; } Apply(status, a, b); } }
    public void LiveSystem(byte[] data) { lock (sync) SystemMessage(data); }
    double AudibleLevel(Voice n) => (n.DrumKey >= 0
        ? Math.Max(0, n.Env) * DrumGain(n.Velocity) * DrumGain(Volume(n.Channel)) * DrumGain(Expression(n.Channel))
        : Math.Max(0, n.Env) * n.Velocity / 127.0 * Volume(n.Channel) / 127.0 * Expression(n.Channel) / 127.0 * n.Boost) * n.StealGain;
    public ChannelView[] Snapshot(bool includeWaveform = true)
    {
        lock (sync) return channels.Select((raw, i) => {
            var c = Effective(i); var v = voices.Where(v => v.Channel == i).ToArray();
            double level = paused ? 0 : Math.Clamp(v.Sum(AudibleLevel), 0, 1);
            return new ChannelView(i + 1, Drum(i) ? "Percussion" : presets.Name(c.Program, c.Msb, c.Lsb), c.Volume, c.Pan, v.Where(n => !n.Released && !n.FadingOut).Select(n => n.Note).Distinct().Count(), c.Muted, c.Expression, c.Bend, c.Mod, c.Reverb, c.Chorus, Drum(i), level, overrides[i], includeWaveform ? Enumerable.Range(0, 128).Select(j => channelScope[i, (channelScopePos + j) % 128]).ToArray() : Array.Empty<float>(), paused ? Array.Empty<double>() : v.OrderBy(n => n.Slot).Select(n => Math.Clamp(n.MeterCaptured ? n.MeterLevel : AudibleLevel(n), 0, 1)).ToArray(), raw.Aftertouch, BendScale(c.Bend) * (raw.BendSemitones == int.MinValue ? options.BendRange : raw.BendSemitones + raw.BendCents), ModWave(frame / (double)Rate * options.ModSpeed) * options.ModDepth * c.Mod / 127.0, c.Program, raw.Sustain,
                raw.BendSemitones == int.MinValue ? options.BendRange : raw.BendSemitones + raw.BendCents,
                raw.PortamentoTime, raw.Portamento, raw.AttackTime, raw.DecayTime, raw.ReleaseTime,
                raw.VibratoDepth, raw.VibratoRate, raw.VibratoDelay, raw.Cut, raw.Resonance, raw.RandomPan && !overrides[i].Pan.HasValue);
        }).ToArray();
    }
    static void UpdateMeter(Voice voice, double sampleLevel)
    {
        // Smooth mean-square output so bar height tracks sustained loudness,
        // not a single waveform peak. The scale stays fixed at full synthesis
        // amplitude and is never normalized to the current MIDI.
        voice.MeterCaptured = true;
        const double smoothing = .001;
        voice.MeterEnergy += (sampleLevel * sampleLevel - voice.MeterEnergy) * smoothing;
        voice.MeterLevel = Math.Sqrt(Math.Max(0, voice.MeterEnergy));
    }
    double masterFine, masterCoarse;
    readonly double[] noteOffsets = new double[128];
    readonly bool[] fromBulk = new bool[128];
    void ResetTuning()
    {
        masterFine = masterCoarse = 0;
        Array.Clear(noteOffsets);
        Array.Clear(fromBulk);
    }
    void TuneNote(int note, ReadOnlySpan<byte> data, bool bulk)
    {
        if (data[0] == 127 && data[1] == 127 && data[2] == 127) return;
        noteOffsets[note] = data[0] - note + (data[1] + 128 * data[2]) / 16384d;
        fromBulk[note] = bulk;
    }
    void UniversalTuning(ReadOnlySpan<byte> b)
    {
        if (b[2] == 4 && b.Length >= 6 && options.MasterTuning)
        {
            if (b[3] == 3) masterFine = (b[4] + 128 * b[5] - 8192) / 8192d;
            if (b[3] == 4) masterCoarse = b[5] - 64;
        }
        if (b[2] != 8) return;
        if (b[3] is 8 or 9 && options.ScaleTuning)
        {
            bool wide = b[3] == 9;
            if (b.Length < (wide ? 31 : 19)) return;
            int mask = (b[4] << 14) | (b[5] << 7) | b[6];
            for (int ch = 0; ch < 16; ch++) if ((mask & (1 << ch)) != 0)
            {
                var scale = channels[ch].Scale ??= new double[12];
                for (int n = 0; n < 12; n++) scale[n] = wide ?
                    (b[7 + 2 * n] + 128 * b[8 + 2 * n] - 8192) / 8192d : (b[7 + n] - 64) / 100d;
            }
        }
        else if (b[3] == 2 && options.SingleTuning && b.Length >= 6 && b.Length >= 6 + 4 * b[5])
        {
            for (int k = 6; k < 6 + 4 * b[5]; k += 4) TuneNote(b[k], b[(k + 1)..], false);
        }
        else if (b[3] == 1 && options.BulkTuning && b.Length >= 406)
        {
            for (int n = 0; n < 128; n++) TuneNote(n, b[(21 + 3 * n)..], true);
        }
    }
    void PartControl(int ch, int id, int value, bool gs)
    {
        var c = channels[ch];
        int cc = gs ? id switch
        {
            0x19 => 7,
            0x1c => 10,
            0x21 => 93,
            0x22 => 91,
            0x30 => 76,
            0x31 => 77,
            0x32 => 74,
            0x33 => 71,
            0x34 => 73,
            0x35 => 75,
            0x36 => 72,
            0x37 => 78,
            _ => -1
        } : id switch
        {
            1 => 0,
            2 => 32,
            0x0b => 7,
            0x0e => 10,
            0x12 => 93,
            0x13 => 91,
            0x15 => 76,
            0x16 => 77,
            0x17 => 78,
            0x18 => 74,
            0x19 => 71,
            0x1a => 73,
            0x1b => 75,
            0x1c => 72,
            _ => -1
        };
        if (cc == 10 && value == 0) { c.RandomPan = true; c.Pan = 64; }
        else if (cc >= 0) Apply(0xb0 | ch, cc, value);
        else if (!gs && id == 3) c.Program = value;
        else if (id == (gs ? 0x15 : 7) && value <= (gs ? 2 : 3))
        {
            bool wasDrum = Drum(ch);
            c.Rhythm = value != 0;
            if (wasDrum != Drum(ch)) voices.RemoveAll(v => v.Channel == ch);
        }
        else if (id == (gs ? 0x13 : 5) && value <= 1) Apply(0xb0 | ch, value == 0 ? 126 : 127, 0);
    }
    // The various manufacturers did not agree on everything. Deal with the supported formats here.
    void SystemMessage(byte[] bytes)
    {
        ReadOnlySpan<byte> b = bytes;
        while (!b.IsEmpty && b[0] == 0xf0) b = b[1..];
        if (!b.IsEmpty && b[^1] == 0xf7) b = b[..^1];
        if (b.Length < 4 || b.Length > 1042) return;
        foreach (byte value in b) if (value > 127) return;
        if (b[0] == 0x41 && b[2] == 0x45) { lcd.Handle(bytes, LcdTime); return; }
        bool universal = b[0] is 0x7e or 0x7f;
        bool gs = b.Length >= 8 && b[0] == 0x41 && b[2] == 0x42 && b[3] == 0x12;
        bool xg = b.Length >= 7 && b[0] == 0x43 && (b[1] & 0xf0) == 0x10;
        if ((universal && b[2] == 9) || (gs && b[4] == 0x40 && b[5] == 0 && b[6] == 0x7f) ||
           (xg && b[3] == 0 && b[4] == 0 && b[5] == 0x7e && b[6] == 0))
        {
            ResetTuning();
            Array.Clear(receiveDrumOff);
            for (int i = 0; i < 16; i++) channels[i] = new Channel { Muted = channels[i].Muted, Reverb = options.DefaultReverb, Chorus = options.DefaultChorus };
            voices.Clear();
        }
        else if (universal) UniversalTuning(b);
        else if (xg && b[3] == 8 && b[4] < 16) PartControl(b[4], b[5], b[6], false);
        else if (gs && b[4] == 0x41 && (b[5] & 15) == 7 && b[7] <= 1) receiveDrumOff[b[6]] = b[7] == 1;
        else if (gs && b[4] == 0x40)
        {
            int part = b[5] & 15;
            int ch = part == 0 ? 9 : part <= 9 ? part - 1 : part;
            var c = channels[ch];
            int id = b[6], v = b[7];
            switch (b[5] >> 4)
            {
                case 1:
                    if (id == 0 && b.Length >= 10) { Apply(0xb0 | ch, 0, v); c.Program = b[8]; }
                    else PartControl(ch, id, v, true);
                    break;
                case 2:
                    if (id == 0x10 && options.PitchBend) { c.BendSemitones = v - 64; c.BendCents = 0; }
                    if (id == 4 && options.Modulation) c.ModFrequency = v;
                    if (id == 6 && options.Modulation) c.ModAmplitude = v;
                    break;
                case 4: if (id == 0) Apply(0xb0 | ch, 32, v); break;
            }
        }
    }
    void ApplyMessage(MidiMessage m) { if (m.Status is 0xf0 or 0xf7) { if (m.Data != null) SystemMessage(m.Data); } else if (m.Status >= 0x80 && m.Status < 0xf0) Apply(m.Status, m.A, m.B); }
    internal int LastSlot { get; private set; } = -1;
    internal int EventIndex => cursor - 1;
    void Apply(int status, int a, int b)
    {
        LastSlot = -1; int ch = status & 15; var c = channels[ch]; a = Math.Clamp(a, 0, 127); b = Math.Clamp(b, 0, 127);
        switch (status & 240)
        {
            case 0x90 when b > 0:
                if (c.Muted) break;
                bool drum = Drum(ch);
                var map = drum ? presets.DrumMap(a) : default;
                int drumKey = drum && map.tone == null ? map.note : -1;
                if (drumKey >= 0 && !SpeakerPercussion.Supported(drumKey)) break;
                if (c.Mono) voices.RemoveAll(v => v.Channel == ch);
                foreach (var old in voices) if (old.Channel == ch && old.Note == a && !old.Released) { old.Held = false; old.Released = true; }
                var o = overrides[ch]; var p = presets.Get(o.Program ?? c.Program, o.Msb ?? c.Msb, o.Lsb ?? c.Lsb); int pitch = a;
                if (drum)
                {
                    pitch = map.note;
                    if (drumKey >= 0)
                        voices.RemoveAll(n => n.Channel == ch && Chokes(drumKey, n.DrumKey));
                    if (map.tone != null) p = presets.Get(map.tone.Program, map.tone.Msb, map.tone.Lsb);
                    else
                    {
                        bool tonal = pitch is 35 or 36 or 41 or 43 or 45 or 47 or 48 or 50 or 67 or 68 or 80 or 81; bool longDecay = pitch is 46 or 49 or 51 or 57 or 59;
                        p = new() { ["OscWave"] = options.RetroPercussion && (pitch is 35 or 36) ? 1 : tonal ? 0 : 5, ["AttackStart"] = 1, ["DecaySpeed"] = longDecay ? .998 : tonal ? .985 : .96, ["DecayStyle"] = 0, ["SustainLevel"] = 0, ["ReleaseSpeed"] = longDecay ? .998 : .97, ["NoiseBaseFreq"] = options.RetroPercussion && (pitch is 38 or 40) ? 3800 : 0, ["LPUsing"] = options.RetroPercussion && (pitch is 35 or 36) ? 0 : 1, ["LPFreqMax"] = tonal ? 1500 : 7000 };
                        if (pitch is 35 or 36) pitch = 36; else if (pitch is 80 or 81) pitch = 96;
                    }
                }
                int start = c.Portamento && !drum && c.LastNote >= 0 ? c.LastNote : pitch;
                // Every oscillator of one note must share its pan position.
                int notePan = c.RandomPan && !o.Pan.HasValue ? random.Next(128) : -1;
                void AddOscillator(double multiplier, double relativeVelocity, bool secondary = true)
                {
                    int voiceLimit = Math.Clamp(Math.Min(options.Polyphony, Volatile.Read(ref realtimeVoiceLimit)), 1, 256);
                    while (voices.Count(v => !v.FadingOut) >= voiceLimit)
                    {
                        int victim = -1; double quietest = double.PositiveInfinity;
                        for (int i = 0; i < voices.Count; i++)
                        {
                            var n = voices[i]; if (n.FadingOut || !n.Released && !n.Drum) continue;
                            double volume = AudibleLevel(n); if (volume < quietest) { quietest = volume; victim = i; }
                        }
                        if (victim < 0)
                        {
                            for (int i = 0; i < voices.Count; i++) if (!voices[i].FadingOut && (victim < 0 || voices[i].Age > voices[victim].Age)) victim = i;
                        }
                        if (victim < 0) break;
                        var stolen = voices[victim];
                        // A hard voice removal makes dense MIDI files click. Keep a
                        // tiny, bounded tail and crossfade it over five milliseconds.
                        var tails = voices.Select((voice, index) => (voice, index)).Where(x => x.voice.FadingOut).OrderBy(x => x.voice.StealFrames).ToArray();
                        if (tails.Length >= 8) voices.RemoveAt(tails[0].index);
                        stolen.FadingOut = true; stolen.StealFrames = Rate / 200; stolen.Slot = -1;
                    }
                    Span<bool> usedSlots = stackalloc bool[256]; usedSlots.Clear();
                    foreach (var existing in voices) if (existing.Slot >= 0 && existing.Slot < usedSlots.Length) usedSlots[existing.Slot] = true;
                    int slot = 0; while (slot < usedSlots.Length && usedSlots[slot]) slot++;
                    if (slot >= usedSlots.Length)
                    {
                        var tail = voices.FindIndex(v => v.FadingOut);
                        if (tail >= 0)
                        {
                            voices.RemoveAt(tail); usedSlots.Clear();
                            foreach (var existing in voices) if (existing.Slot >= 0 && existing.Slot < usedSlots.Length) usedSlots[existing.Slot] = true;
                            slot = 0; while (slot < usedSlots.Length && usedSlots[slot]) slot++;
                        }
                        if (slot < 0 || slot >= usedSlots.Length) slot = 0;
                    }
                    var v = new Voice
                    {
                        Channel = ch,
                        Note = a,
                        PitchNote = pitch,
                        Slot = slot,
                        RetroHit = options.RetroPercussion,
                        DrumKey = drumKey,
                        Secondary = secondary,
                        StartNote = start,
                        FrequencyMultiplier = multiplier,
                        PortaDuration = c.Portamento ? c.PortamentoTime / 1000.0 : 0,
                        Detune = drum ? 0 : (random.NextDouble() * 2 - 1) * options.Detune,
                        Velocity = Math.Clamp((int)Math.Round(b * relativeVelocity), 1, 127),
                        P = p,
                        Env = Math.Clamp(p.GetValueOrDefault("AttackStart", 1), 0, 1),
                        Attacking = p.GetValueOrDefault("AttackStart", 1) < 1,
                        Drum = drum
                    };
                    if (drum)
                    {
                        v.SpeakerKey = SpeakerPercussion.SpeakerKey(drumKey, a, map.tone);
                        if (drumKey < 0 && v.SpeakerKey >= 0)
                            v.StrikeHz = 440 * Math.Pow(2, (pitch - 69) / 12.0);
                    }
                    if (drumKey >= 0)
                    {
                        v.Sound.Pan = notePan >= 0 ? notePan : Pan(ch);
                        // Capture the wheel here, before subsequent events at the same tick.
                        double range = c.BendSemitones == int.MinValue ? options.BendRange : c.BendSemitones + c.BendCents;
                        v.Sound.Pitch = options.PitchBend && UsesNotePitch(drumKey)
                            ? Math.Pow(2, BendScale(c.Bend) * range / 12) : 1;
                    }
                    if (notePan >= 0)
                    {
                        double right = Math.Clamp(.5 + (notePan / 127d - .5) * options.Stereo, 0, 1);
                        v.NotePan = notePan;
                        v.NoteLeft = Math.Sqrt(1 - right);
                        v.NoteRight = Math.Sqrt(right);
                    }
                    v.Prepare(); v.UpdateEnvelopeTiming(options.AttackChanges ? c.AttackTime : 64, options.DecayChanges ? c.DecayTime : 64, options.ReleaseChanges ? c.ReleaseTime : 64); voices.Add(v); if (LastSlot < 0) LastSlot = slot;
                }
                AddOscillator(1, 1, false);
                if (options.MultiOsc && p.GetValueOrDefault("MultiNote1") > 0)
                {
                    AddOscillator(p["MultiNote1"], p.GetValueOrDefault("MultiVol1", .75));
                    if (p.GetValueOrDefault("MultiNote2") > 0) AddOscillator(p["MultiNote2"], p.GetValueOrDefault("MultiVol2", .75));
                }
                c.LastNote = pitch;
                break;
            case 0x80:
            case 0x90:
                if (receiveDrumOff[a]) voices.RemoveAll(n => n.Channel == ch && n.Drum && n.Note == a);
                if ((status & 240) == 0x90 && Drum(ch))
                {
                    var offMap = presets.DrumMap(a);
                    if (offMap.tone == null && StopsOnZeroVelocity(offMap.note))
                        voices.RemoveAll(n => n.Channel == ch && n.DrumKey == offMap.note);
                }
                foreach (var v in voices) if (v.Channel == ch && v.Note == a && !v.Released && !v.Drum) { if (LastSlot < 0) LastSlot = v.Slot; v.Held = c.Sustain; v.Released = !c.Sustain; }
                break;
            case 0xC0: c.Program = a; break;
            case 0xD0: c.Aftertouch = a; break;
            case 0xE0: c.Bend = a | (b << 7); break;
            case 0xB0:
                switch (a)
                {
                    case 5: c.PortamentoTime = b == 0 ? 0 : (int)Math.Round(500 * Math.Pow(2, 5 * (b - 127) / 126.0)); break;
                    case 65: c.Portamento = b >= 64; break;
                    case 126: c.Mono = true; voices.RemoveAll(v => v.Channel == ch); break;
                    case 127: c.Mono = false; voices.RemoveAll(v => v.Channel == ch); break;
                    case 101: c.RpnMsb = b; c.NrpnMsb = c.NrpnLsb = 127; break;
                    case 100: c.RpnLsb = b; c.NrpnMsb = c.NrpnLsb = 127; break;
                    case 98: c.NrpnLsb = b; c.RpnMsb = c.RpnLsb = 127; break;
                    case 99: c.NrpnMsb = b; c.RpnMsb = c.RpnLsb = 127; break;
                    case 71: case 74: case 72: case 73: case 75: case 76: case 77: case 78: ApplySynthesisController(ch, a, b); break;
                    case 6: c.DataMsb = b; UpdateRpn(ch, c); break;
                    case 38: c.DataLsb = b; UpdateRpn(ch, c); break;
                    case 0: c.Msb = b; c.BankSelected = true; break;
                    case 32: c.Lsb = b; c.BankSelected = true; break;
                    case 1: c.Mod = b; break;
                    case 91: c.Reverb = b; break;
                    case 93: c.Chorus = b; break;
                    case 7: c.Volume = b; break;
                    case 10: c.RandomPan = false; c.Pan = b; break;
                    case 11: c.Expression = b; break;
                    case 64: c.Sustain = b >= 64; if (!c.Sustain) foreach (var v in voices.Where(v => v.Channel == ch && v.Held)) { v.Held = false; v.Released = true; } break;
                    case 120: voices.RemoveAll(v => v.Channel == ch); break;
                    case 121: c.SetFilter(64, 0); c.Bend = 8192; c.Expression = 127; c.Mod = 0; c.Pan = 64; c.RandomPan = false; c.Aftertouch = 0; c.Sustain = false; c.Portamento = false; c.PortamentoTime = 40; c.RpnMsb = c.RpnLsb = c.NrpnMsb = c.NrpnLsb = 127; c.AttackTime = c.DecayTime = c.ReleaseTime = c.VibratoRate = c.VibratoDepth = c.VibratoDelay = 64; foreach (var voice in voices.Where(v => v.Channel == ch)) voice.UpdateEnvelopeTiming(64, 64, 64); foreach (var v in voices.Where(v => v.Channel == ch && v.Held)) { v.Held = false; v.Released = true; } break;
                    case 123: case 124: case 125: foreach (var v in voices.Where(v => v.Channel == ch && !v.Released)) { v.Held = c.Sustain && !v.Drum; v.Released = !v.Held; } break;
                }
                break;
        }
    }
    void ApplySynthesisController(int ch, int cc, int value)
    {
        var c = channels[ch];
        switch (cc)
        {
            case 71: c.SetFilter(c.Cut, value); break;
            case 74: c.SetFilter(value, c.Resonance); break;
            case 72: if (options.ReleaseChanges) c.ReleaseTime = value; break;
            case 73: if (options.AttackChanges) c.AttackTime = value; break;
            case 75: if (options.DecayChanges) c.DecayTime = value; break;
            case 76: if (options.ModSpeedChanges) c.VibratoRate = value; break;
            case 77: if (options.AutoModChanges && options.Modulation) c.VibratoDepth = value; break;
            case 78: if (options.AutoModChanges) c.VibratoDelay = value; break;
        }
        if (cc is 72 or 73 or 75) foreach (var v in voices.Where(v => v.Channel == ch)) v.UpdateEnvelopeTiming(c.AttackTime, c.DecayTime, c.ReleaseTime);
    }
    void UpdateRpn(int ch, Channel c)
    {
        if (c.NrpnMsb == 1)
        {
            int cc = c.NrpnLsb switch { 8 => 76, 9 => 77, 10 => 78, 32 => 74, 33 => 71, 99 => 73, 100 => 75, 102 => 72, _ => 0 };
            if (cc != 0) ApplySynthesisController(ch, cc, c.DataMsb);
            return;
        }
        if (c.RpnMsb != 0) return;
        if (c.RpnLsb == 0 && options.PitchBend) { c.BendSemitones = Math.Min(24, c.DataMsb); c.BendCents = Math.Min(99, c.DataLsb) / 100.0; }
        else if (c.RpnLsb == 1 && options.Tuning) c.FineTune = (((c.DataMsb << 7) | c.DataLsb) - 8192) / 8192.0;
        else if (c.RpnLsb == 2 && options.Tuning) c.CoarseTune = c.DataMsb - 64;
    }
    // A busy MIDI may have hundreds of messages due at once. Give the audio a chance to keep up.
    void Events()
    {
        if (!playing || song == null) return;
        int budget = 256;
        while (budget-- > 0 && cursor < song.Messages.Count && song.Messages[cursor].Time <= eventTime)
        {
            var m = song.Messages[cursor++]; ApplyMessage(m); MessagePlayed?.Invoke(m);
            if ((m.Status & 0xf0) == 0xb0)
            {
                if (options.GlobalLoop && (m.A == 111 || m.A == 118 || options.ZunLoops && m.A == 2)) { globalCursor = cursor; globalTime = m.Time; }
                if (options.SectionLoop && (!options.SectionRequiresLoop || loop) && m.A == 116) { sectionCursor = cursor; sectionTime = m.Time; sectionRemaining = m.B == 0 ? -1 : m.B; }
                if (options.SectionLoop && (!options.SectionRequiresLoop || loop) && m.A == 117 && sectionCursor >= 0 && sectionRemaining != 0 && m.Time > sectionTime)
                {
                    if (sectionRemaining > 0) sectionRemaining--; voices.Clear(); cursor = sectionCursor; eventTime = sectionTime; return;
                }
                if (options.GlobalLoop && loop && (m.A == 119 || options.ZunLoops && m.A == 4) && m.Time > globalTime)
                {
                    voices.Clear(); PlaybackEnded?.Invoke(); cursor = globalCursor; eventTime = globalTime; return;
                }
            }
        }
        // Do not drop a due note-off when a dense event burst spans samples.
        if (cursor < song.Messages.Count && song.Messages[cursor].Time <= eventTime) return;
        if (eventTime >= song.Duration)
        {
            if (loop && song.Duration > 0) { PlaybackEnded?.Invoke(); if (options.GlobalLoop && globalCursor > 0 && globalTime < song.Duration) { voices.Clear(); cursor = globalCursor; eventTime = globalTime; } else Reset(); return; }
            playing = false; foreach (var v in voices) { v.Released = true; v.Held = false; }
            PlaybackEnded?.Invoke();
        }
    }
    double ModulationAt(Voice v)
    {
        var c = channels[v.Channel];
        double manual = (overrides[v.Channel].Mod ?? c.Mod) / 127.0;
        double speedScale = c.VibratoRate <= 64 ? Math.Pow(4, (c.VibratoRate - 64) / 64.0) : Math.Pow(3, (c.VibratoRate - 64) / 63.0);
        double depth = c.VibratoDepth <= 64 ? v.AutoDepth * c.VibratoDepth / 64.0 : v.AutoDepth + 3 * Math.Pow((c.VibratoDepth - 64) / 63.0, 2);
        double delay = c.VibratoDelay <= 64 ? v.AutoDelay * Math.Pow(c.VibratoDelay / 64.0, 2) : v.AutoDelay + 2.5 * (c.VibratoDelay - 64) / 63.0;
        double fade = delay <= 0 ? 1 : Math.Clamp((v.Age - delay) / delay, 0, 1);
        return ModWave(v.Age * options.ModSpeed * speedScale) * options.ModDepth * (manual + depth * fade);
    }
    double Freq(Voice v, bool allowDetune = true)
    {
        var c = channels[v.Channel];
        double pitch = options.Portamento && v.PortaDuration > 0 && v.Age < v.PortaDuration ? v.StartNote + (v.PitchNote - v.StartNote) * v.Age / v.PortaDuration : v.PitchNote;
        int key = Math.Clamp(v.PitchNote, 0, 127);
        if (options.Tuning) pitch += c.CoarseTune + c.FineTune;
        if (options.MasterTuning) pitch += masterCoarse + masterFine;
        if (options.ScaleTuning && c.Scale is { } scale) pitch += scale[key % 12];
        if (fromBulk[key] ? options.BulkTuning : options.SingleTuning) pitch += noteOffsets[key];
        double modPitch = c.ModFrequency <= 10 ? v.ModPitch * c.ModFrequency / 10 : v.ModPitch + (c.ModFrequency - 10) / 10d;
        double range = c.BendSemitones == int.MinValue ? options.BendRange : c.BendSemitones + c.BendCents;
        return 440 * v.FrequencyMultiplier * Math.Pow(2, (pitch - 69 + (allowDetune ? v.Detune : 0) + BendScale(c.Bend) * range + ModulationAt(v) * modPitch) / 12);
    }
    double BendScale(int bend) { double x = (bend - 8192) / 8192.0; return options.ExponentialBend ? Math.Sign(x) * x * x : x; }
    internal static double ModulationSample(EngineOptions o, double phase)
    {
        static double Wave(int shape, double p)
        {
            p -= Math.Floor(p);
            return shape switch
            {
                1 => p < .5 ? 1 : -1,
                2 => 2 * p - 1,
                3 => 1 - 2 * p,
                4 => 1 - 4 * Math.Abs(p - .5),
                5 => 2 * Math.Sin(Math.PI * p) - 1,
                _ => Math.Sin(2 * Math.PI * p)
            };
        }
        double first = Wave(o.ModShape1, phase);
        return o.ModShape2Enabled ? first * (1 - o.ModMix) + Wave(o.ModShape2, phase + o.ModOffset) * o.ModMix : first;
    }
    double ModWave(double phase) => ModulationSample(options, phase);
    const int SineSize = 4096;
    // A table saves having to ask the maths library for thousands of identical sine calculations.
    static readonly double[] sine = Enumerable.Range(0, SineSize + 1).Select(i => Math.Sin(2 * Math.PI * i / SineSize)).ToArray();
    static double Sine(double p) { double x = p * SineSize; int i = Math.Min(SineSize - 1, (int)x); return sine[i] + (sine[i + 1] - sine[i]) * (x - i); }
    static double Shape(int wave, double p) => wave switch { 0 => Sine(p), 1 => p < .5 ? 1 : -1, 2 => 2 * p - 1, 3 => 1 - 2 * p, 4 => 1 - 4 * Math.Abs(p - .5), _ => 0 };
    static double Advance(double phase, double frequency) { double next = phase + frequency / Rate; return next >= 1 ? next - 1 : next; }
    // The note-off message begins the release stage. It does not necessarily mean silence just yet.
    void Envelope(Voice v)
    {
        if (v.Released || v.Drum && v.Age > .25) { v.ReleaseAge += 1.0 / Rate; v.Env = v.ReleaseLinear ? v.Env - v.ReleaseFactor : v.Env * v.ReleaseFactor; }
        else if (v.Attacking)
        {
            v.Env = v.AttackLinear ? Math.Min(1, v.Env + v.AttackFactor) : Math.Min(1, Math.Max(v.Env, .0001) * v.AttackFactor);
            if (v.Env >= .99999) { v.Env = 1; v.Attacking = false; }
        }
        else
        {
            v.Env = v.DecayStyle switch { 1 => Math.Max(v.Sustain, v.Env - v.DecayFactor), 2 => v.Sustain + (v.Env - v.Sustain) * v.DecayFactor, _ => Math.Max(v.Sustain, v.Env * v.DecayFactor) };
        }
        v.Age += 1.0 / Rate;
    }
    // Update modulation and filter coefficients at a sub-millisecond control
    // rate rather than doing pow/sin/cos/exp and hash lookups per audio sample.
    void UpdateVoiceDSP(Voice v)
    {
        v.CachedHz = Math.Clamp(Freq(v), .1, Rate * .49);
        v.Tremolo = Math.Max(0, 1 + ModulationAt(v) * (v.ModVolume + (2 - v.ModVolume) * channels[v.Channel].ModAmplitude / 127d));
        if (!options.Filters || !v.UseFilter) return;
        double cutoff = (v.FilterEnvelope ? v.FilterMin + (v.FilterMax - v.FilterMin) * v.Env * v.FilterVelocity : v.FilterMax * v.FilterVelocity) + v.FilterTrack * v.CachedHz;
        v.CutoffHz = cutoff = Math.Clamp(cutoff, 20, 20000);
        double w = 2 * Math.PI * cutoff / Rate, cos = Math.Cos(w), alpha = Math.Sin(w) / (2 * v.FilterQ), a0 = 1 + alpha;
        v.B0 = (1 - cos) / (2 * a0); v.B1 = 2 * v.B0; v.B2 = v.B0;
        v.A1 = -2 * cos / a0; v.A2 = (1 - alpha) / a0;
    }
    // One step of the synth clock, with or without sound-card output.
    void Step(bool sound, out float left, out float right)
    {
        if (paused) { left = right = 0; return; }
        Events(); double l = 0, r = 0, revL = 0, revR = 0, choL = 0, choR = 0; bool collect = sound && frame % 4 == 0; if (sound) { if ((frame & 31) == 0) UpdateChannelMix(); Array.Clear(channelMix); Array.Clear(toneRight); Array.Clear(drumLeft); Array.Clear(drumRight); Array.Clear(distortionLevels); }
        for (int i = voices.Count - 1; i >= 0; i--)
        {
            var v = voices[i];
            if (v.DrumKey >= 0)
            {
                // TONE remaps have DrumKey=-1 and use the normal instrument engine.
                if (v.Sound.Position == 0)
                {
                    drumSeed = unchecked(drumSeed * 1664525u + 1013904223u);
                    StartDrum(v, v.RetroHit, v.Sound.Pan, drumSeed, options.Stereo, ref speakerNoiseSeed);
                }
                double hit = DrumSample(v, options, ref speakerNoiseSeed);
                if (v.Sound.RawEnvelope <= SpeakerPercussion.EndEnvelope)
                    voices.RemoveAt(i);
                if (v.FadingOut)
                {
                    if (--v.StealFrames <= 0) { voices.Remove(v); continue; }
                    v.StealGain = v.StealFrames / (Rate / 200.0);
                    hit *= v.StealGain;
                }
                if (sound) UpdateMeter(v, hit * Math.Max(Math.Abs(v.Sound.Left), Math.Abs(v.Sound.Right)) * drumExpression[v.Channel] * percussionGain[v.Channel]);

                if (sound && double.IsFinite(hit))
                {
                    drumLeft[v.Channel] += hit * v.Sound.Left;
                    drumRight[v.Channel] += hit * v.Sound.Right;
                }
                continue;
            }
            Envelope(v);
            if (!double.IsFinite(v.Env) || v.ReleaseAge >= 20 || v.Env < .0004 && (v.Released || v.Age > .03)) { voices.RemoveAt(i); continue; }
            if (v.FadingOut)
            {
                if (--v.StealFrames <= 0) { voices.RemoveAt(i); continue; }
                v.StealGain = v.StealFrames / (Rate / 200.0);
            }
            if (!sound) continue;
            if (v.CachedHz == 0 || (frame & 31) == 0) UpdateVoiceDSP(v);
            double hz = v.CachedHz; int wave = v.Wave; double sample;
            if (wave == 5)
            {
                // NoiseBaseFreq is the pitch at which noise updates at 44.1 kHz.
                double ratio = v.NoiseBase > 0 ? Math.Min(1, hz / v.NoiseBase) : 1;
                v.NoisePhase += ratio; if (v.NoisePhase >= 1) { v.NoisePhase %= 1; v.Noise = random.NextDouble() * 2 - 1; }
                sample = v.Noise;
            }
            else { v.Phase = Advance(v.Phase, hz); sample = Shape(wave, v.Phase); }
            if (options.Glitches) { if (!v.SampleInitialized || (frame & 3) == 0) { v.HeldSample = sample; v.SampleInitialized = true; } sample = v.HeldSample; }
            if (options.Safety.SmoothAttack && !v.Drum && v.Age < .001) sample *= v.Age * 1000;
            sample *= v.Env * (v.Velocity / 127.0) * expressionGain[v.Channel] * v.Boost * v.Tremolo * v.StealGain;
            if (options.Filters && v.UseFilter)
            {
                double filtered = v.B0 * sample + v.Z1;
                v.Z1 = v.B1 * sample - v.A1 * filtered + v.Z2; v.Z2 = v.B2 * sample - v.A2 * filtered;
                sample = filtered;
            }
            if (!double.IsFinite(sample)) { sample = 0; v.Z1 = v.Z2 = 0; }
            if (sound) UpdateMeter(v, sample * (volumeGain[v.Channel] / ToneMixGain));
            if (v.NotePan >= 0 && channels[v.Channel].RandomPan && !overrides[v.Channel].Pan.HasValue)
            {
                channelMix[v.Channel] += sample * v.NoteLeft;
                toneRight[v.Channel] += sample * v.NoteRight;
            }
            else if (channels[v.Channel].RandomPan && !overrides[v.Channel].Pan.HasValue)
            {
                channelMix[v.Channel] += sample * .7071067811865476;
                toneRight[v.Channel] += sample * .7071067811865476;
            }
            else channelMix[v.Channel] += sample;
            distortionLevels[v.Channel] = v.Distortion; distortionAfter[v.Channel] = v.DistAfter;
        }
        if (sound) for (int ch = 0; ch < 16; ch++)
        {
            bool split = channels[ch].RandomPan && !overrides[ch].Pan.HasValue;
            double sample = channelMix[ch], other = toneRight[ch];
            double dl = drumLeft[ch] * drumExpression[ch], dr = drumRight[ch] * drumExpression[ch];
            if (options.Filters && channels[ch].Cut < 64)
            {
                sample = channels[ch].Filter(sample);
                if (split) other = channels[ch].FilterRight(other);
                channels[ch].FilterDrums(ref dl, ref dr);
            }
            if (sample == 0 && other == 0 && dl == 0 && dr == 0) continue;
            if (distortionLevels[ch] > 0)
            {
                double divisor = Math.Max(.01, 1 - distortionLevels[ch]);
                sample = Math.Tanh(sample / divisor) * distortionAfter[ch];
                if (split) other = Math.Tanh(other / divisor) * distortionAfter[ch];
            }
            // Expression is before distortion, volume after it, as in Rev134.
            sample *= volumeGain[ch];
            dl *= percussionGain[ch]; dr *= percussionGain[ch];
            channelMix[ch] = sample + (dl + dr) * .7071067811865476;
            double sl = (split ? sample : sample * leftPan[ch]) + dl;
            double sr = (split ? other * volumeGain[ch] : sample * rightPan[ch]) + dr;
            if (split) channelMix[ch] = (sl + sr) * .7071067811865476;
            l += sl; r += sr;
            if (options.Effects) { double rv = reverbGain[ch], chMix = chorusGain[ch]; revL += sl * rv; revR += sr * rv; choL += sl * chMix; choR += sr * chMix; }
        }
        if (sound && options.Effects)
        {
            if (Math.Abs(revL) + Math.Abs(revR) + Math.Abs(choL) + Math.Abs(choR) > 1e-9) lastEffectFrame = frame;
            double el = echoL[effectPos], er = echoR[effectPos]; echoL[effectPos] = revL + er * .32; echoR[effectPos] = revR + el * .32;
            l += el * .32; r += er * .32; effectPos = (effectPos + 1) % echoL.Length;
            int delay = chorusDelay;
            int read = (chorusPos - delay + chorusL.Length) % chorusL.Length;
            l += chorusL[read] * .5; r += chorusR[read] * .5; chorusL[chorusPos] = choL; chorusR[chorusPos] = choR; chorusPos = (chorusPos + 1) % chorusL.Length;
        }
        if (collect) { for (int i = 0; i < 16; i++) channelScope[i, channelScopePos] = (float)Math.Tanh(channelMix[i]); channelScopePos = (channelScopePos + 1) % 128; }
        if (playing) eventTime += speed / Rate;
        frame++;
        left = (float)Math.Tanh(l * gain); right = (float)Math.Tanh(r * gain);
        if (sound)
        {
            if (gain <= 0 || !double.IsFinite(gain)) { left = right = 0; protection.Reset(); }
            else protection.Process(ref left, ref right, options.Safety);
        }
        if (options.Mix8Bit) { left = Math.Clamp(MathF.Round(left * 128), -128, 127) / 128; right = Math.Clamp(MathF.Round(right * 128), -128, 127) / 128; }
    }
    public int Read(float[] buffer, int offset, int count)
    {
        // Bound the time the render thread holds the state lock. GUI and live MIDI
        // can observe state without waiting on an entire large buffer.
        for (int block = 0; block < count; block += 512)
        {
            int end = Math.Min(count, block + 512);
            lock (sync)
            {
                if (paused || (!playing && voices.Count == 0 && (!options.Effects || frame - lastEffectFrame > Rate * 8)))
                {
                    protection.Reset(); Array.Clear(buffer, offset + block, end - block);
                    if (!paused) { Array.Clear(channelScope); }

                }
                else for (int i = block; i + 1 < end; i += 2) { Step(true, out var l, out var r); buffer[offset + i] = l; buffer[offset + i + 1] = r; }
            }
        }
        if ((count & 1) != 0) buffer[offset + count - 1] = 0;
        return count;
    }
    // If the sound thread is busy, skip this frame of the GUI. Its next frame will be along shortly.
    public bool TryReadDisplay(Action read)
    {
        if (!Monitor.TryEnter(sync)) return false;
        try { read(); return true; } finally { Monitor.Exit(sync); }
    }
    internal void MotorNotes(double[] notes)
    {
        Array.Clear(notes);
        lock (sync)
        {
            if (paused || gain == 0) return;
            foreach (var v in voices)
            {
                if (v.Released || v.Secondary || v.Drum || channels[v.Channel].Muted ||
                   Volume(v.Channel) == 0 || Expression(v.Channel) == 0) continue;
                notes[v.Channel] = Freq(v, false);
            }
        }
    }
    // Rev134 0x498E38: a short closed hat or muted triangle can finish
    // underneath the next strike. Rides retrigger independently.
    static bool Chokes(int incoming, int sounding) => incoming switch
    {
        42 or 44 or 46 => sounding is 44 or 46,
        80 or 81 => sounding == 81,
        38 or 40 or 49 or 51 or 53 or 57 or 59 => sounding == incoming,
        _ => false
    };
    static bool StopsOnZeroVelocity(int key) => key is 38 or 40 or 42 or 44 or 46 or 49 or 57 or 80 or 81;
    internal int SpeakerSlot { get; private set; } = -1;
    Voice? lastNoiseHit;
    uint speakerNoiseSeed = 134;
    internal double SpeakerNoiseRateHz { get; private set; } = 8600;
    long drumUntil;
    double speakerNoiseProbability;
    readonly Voice?[] drumSlots = new Voice?[256];
    readonly HashSet<int> speakerDivisors = new();
    readonly Voice?[] speakerSlots = new Voice?[256];
    // The PC speaker has rather fewer physical voices than the sound card (one!). Pick a note accordingly.
    public (double Frequency, int Count) SpeakerStep(int frames, double minimum, double cutoff, bool advance = true)
    {
        lock (sync)
        {
            SpeakerSlot = -1;
            if (paused) return (0, 0);
            for (int i = 0; i < frames; i++) Step(false, out _, out _);
            if (gain == 0 || voices.Count == 0) { lastNoiseHit = null; lastSpeakerSlot = -1; drumUntil = 0; return (0, 0); }
            Array.Clear(speakerSlots);
            Array.Clear(drumSlots);
            int firstDrum = -1;
            int limit = 0;
            for (int i = voices.Count - 1; i >= 0; i--)
            {
                var v = voices[i];
                if (v.Secondary || v.FadingOut) continue;
                double scale = (options.SpeakerVolume ? Volume(v.Channel) / 127.0 : 1) *
                             (options.SpeakerExpression ? Expression(v.Channel) / 127.0 : 1);
                int key = v.SpeakerKey;
                if (key >= 0)
                {
                    if (v.DrumKey >= 0)
                    {
                        // Native percussion uses the raw Rev134 cutoff.
                        if (!SpeakerPercussion.SpeakerSupported(key) || v.Sound.RawEnvelope * .66f <= cutoff) continue;
                    }
                    else if ((options.SpeakerEnvelope ? v.Env : 1) * scale <= cutoff) continue;
                    if (SpeakerPercussion.IsImpact(key) && v.Age >= SpeakerPercussion.ImpactDuration(key)) continue;
                    drumSlots[v.Slot] = v;
                    var current = firstDrum < 0 ? null : drumSlots[firstDrum];
                    // Repeated strikes must start a fresh attack even when an
                    // older hit still occupies the lowest numbered slot.
                    if (current == null || key > current.SpeakerKey ||
                       (key == current.SpeakerKey && (SpeakerPercussion.IsImpact(key)
                           ? v.Age < current.Age : v.Slot < firstDrum))) firstDrum = v.Slot;
                    continue;
                }
                // A noise preset has no pitch to put in the melody queue.
                if (v.Drum && v.Wave == 5) continue;
                // Ordinary melodic notes resume once percussion finishes.
                if (!v.Attacking && scale * (options.SpeakerEnvelope ? v.Env : 1) < cutoff) continue;
                speakerSlots[v.Slot] = v; limit = Math.Max(limit, v.Slot + 1);
            }
            // Native Rev134 chooses the highest eligible percussion note,
            // and drives noise with Rnd <= min(.5, .05 + rawEnvelope*.1).
            if (firstDrum >= 0)
            {
                // A noise run in the executable lasts five milliseconds.
                // Preserve its selected voice and probability for that interval.
                // Voice slots are recycled when a hit is choked or stolen.
                if (frame < drumUntil && lastNoiseHit is Voice prior && drumSlots[prior.Slot] == prior)
                    firstDrum = prior.Slot;
                var drum = drumSlots[firstDrum]!;
                SpeakerSlot = firstDrum;
                if (SpeakerPercussion.IsImpact(drum.SpeakerKey))
                {
                    lastNoiseHit = null; drumUntil = 0;
                    SpeakerNoiseRateHz = SpeakerPercussion.ImpactRate;
                    double pitch = drum.DrumKey >= 0 ? drum.CachedHz : drum.StrikeHz;
                    bool pulse = SpeakerPercussion.ImpactGate(drum.SpeakerKey, drum.Age, pitch,
                        drum.Velocity / 127.0, ref speakerNoiseSeed);
                    return (pulse ? 1 : 0, SpeakerPercussion.DirectNoise);
                }
                if (SpeakerPercussion.IsNoise(drum.DrumKey))
                {
                    if (drum != lastNoiseHit || frame >= drumUntil)
                    {
                        lastNoiseHit = drum; drumUntil = frame + Rate / 200;
                        SpeakerNoiseRateHz = SpeakerPercussion.NoiseRate(drum.DrumKey, drum.Sound.SampleRate);
                        speakerNoiseProbability = SpeakerPercussion.GateProbability(drum.Sound.RawEnvelope);
                    }
                    bool high = SpeakerPercussion.NextVbRandom(ref speakerNoiseSeed) <= speakerNoiseProbability;
                    return (high ? 1 : 0, SpeakerPercussion.DirectNoise);
                }
                lastNoiseHit = null; drumUntil = 0;
                return (Math.Clamp(drum.CachedHz, 1, 18000), SpeakerPercussion.PitchedDrum);
            }
            lastNoiseHit = null; drumUntil = 0;
            speakerDivisors.Clear();
            int first = -1, next = -1; double firstHz = 0, nextHz = 0;
            for (int slot = 0; slot < limit; slot++)
            {
                if (speakerSlots[slot] is not Voice v) continue;
                double hz = PitMath.Fold(Freq(v, false) * 2, minimum);
                int divisor = PitMath.Divisor(hz);
                if (divisor == 0 || !speakerDivisors.Add(divisor)) continue;
                if (first < 0) { first = slot; firstHz = hz; }
                if (next < 0 && (slot > lastSpeakerSlot || (!advance && slot == lastSpeakerSlot))) { next = slot; nextHz = hz; }
            }
            SpeakerSlot = lastSpeakerSlot = next < 0 ? first : next;
            return (next < 0 ? firstHz : nextHz, speakerDivisors.Count);
        }
    }
}