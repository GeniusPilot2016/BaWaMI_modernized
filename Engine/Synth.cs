using NAudio.Wave;
using System.Collections.ObjectModel;
namespace Bawami.Engine;

public record ChannelView(int Number,string Instrument,int Volume,int Pan,int Active,bool Muted,int Expression,int Bend,int Mod,int Reverb,int Chorus,bool Drum,double Level,ChannelOverride Override,float[] Waveform,double[] NoteLevels,int Aftertouch,double BendSemitones,double ModulationSemitones);
public sealed class Synth : ISampleProvider
{
    public const int Rate=44100;
    public event Action<MidiMessage>? MessagePlayed;
    public event Action? PlaybackEnded;
    readonly object sync=new();
    Presets presets=new();
    readonly Random random=new(134);
    readonly CanvasLcd lcd=new();
    public (string,bool[,]?) Lcd(){lock(sync)return lcd.View(eventTime);}
    sealed class Channel
    {
        public int Program,Msb,Lsb,Volume=127,Pan=64,Expression=127,Bend=8192,Mod,Reverb,Chorus,Aftertouch,RpnMsb=127,RpnLsb=127,DataMsb=2,DataLsb,BendSemitones=-1;public double CoarseTune,FineTune,BendCents;
        public int NrpnMsb=127,NrpnLsb=127,VibratoRate=64,VibratoDepth=64,VibratoDelay=64,AttackTime=64,DecayTime=64,ReleaseTime=64;
        public bool Sustain,Muted,Mono,Portamento;public int PortamentoTime=40,LastNote=-1;
    }
    sealed class Voice
    {
        public int Channel,Note,Velocity,PitchNote,Slot,StartNote=-1;public double Detune,PortaDuration,FrequencyMultiplier=1;
        public bool Released,Held,Drum,Attacking;
        public double Env,Phase,Phase1,Phase2,Age,Filter,Noise,NoisePhase,ReleaseAge;
        public required Dictionary<string,double> P;
        public double Get(string k,double fallback=0)=>P.GetValueOrDefault(k,fallback);
        // Cache static instrument parameters at note-on, not 44,100 times/s.
        public double AttackFactor,DecayFactor,ReleaseFactor,Sustain,Boost,NoiseBase,ModPitch,ModVolume,AutoDepth,AutoDelay;
        public double FilterMin,FilterMax,FilterTrack,FilterVelocity,FilterQ,Distortion,DistAfter;
        public double CachedHz,Tremolo=1,B0,B1,B2,A1,A2,Z1,Z2,HeldSample;
        public bool SampleInitialized;
        public bool AttackLinear,ReleaseLinear,UseFilter,FilterEnvelope;
        public int Wave,DecayStyle;
        public void Prepare()
        {
            AttackLinear=Get("AttackIsLin",1)==1;ReleaseLinear=Get("ReleaseIsLin")==1;
            DecayStyle=(int)Get("DecayStyle");Sustain=Math.Clamp(Get("SustainLevel",.9),0,1);
            UpdateEnvelopeTiming(64,64,64);
            Wave=(int)Get("OscWave",1);Boost=Get("VolBoost",1);NoiseBase=Get("NoiseBaseFreq");
            ModPitch=Get("ModToFreq",1);ModVolume=Get("ModToVol");AutoDepth=Get("ModAutoDepth");AutoDelay=Get("ModAutoDelay",.31);
            UseFilter=Get("LPUsing")!=0;FilterEnvelope=Get("LPEnvLink")!=0;FilterMin=Get("LPFreqMin",50);FilterMax=Get("LPFreqMax",2000);FilterTrack=Get("LPFreqNote");FilterQ=Math.Clamp(Get("LPResonance",.5),.5,8);
            FilterVelocity=1-Get("LPVelRatio")*(1-Math.Pow(Velocity/127.0,1+Get("LPVelCurve")*.5));
            Distortion=Math.Clamp(Get("DistLevel"),0,1);DistAfter=Get("DistAfterVol",1);
        }
        public void UpdateEnvelopeTiming(int attack,int decay,int release)
        {
            const double dt=1000.0/Rate;
            static double TimeScale(int value)=>Math.Pow(2,(value-64)/16.0);
            double a=Get("AttackSpeed",1),d=Get("DecaySpeed",.9975),r=Get("ReleaseSpeed",.975);
            double at=dt/TimeScale(attack),de=dt/TimeScale(decay),re=dt/TimeScale(release);
            AttackFactor=attack==0?(AttackLinear?1:100000):AttackLinear?a*at:Math.Pow(Math.Max(a,1),at);
            DecayFactor=decay==0?(DecayStyle==1?1:0):DecayStyle==1?d*de:Math.Pow(Math.Clamp(DecayStyle==2?1-d:d,0,1),de);
            ReleaseFactor=release==0?(ReleaseLinear?1:0):ReleaseLinear?Math.Max(1.0/(Rate*20),r*re):Math.Pow(Math.Clamp(r,0,.999999),re);
        }
    }
    Channel[] channels=Enumerable.Range(0,16).Select(_=>new Channel()).ToArray();
    readonly List<Voice> voices=new();
    ChannelOverride[] overrides=Enumerable.Range(0,16).Select(_=>new ChannelOverride()).ToArray();
    EngineOptions options=new();
    readonly float[] scope=new float[512];
    readonly float[,] channelScope=new float[16,128];
    readonly double[] channelMix=new double[16],distortionLevels=new double[16],distortionAfter=new double[16];
    readonly double[] expressionGain=new double[16],volumeGain=new double[16],leftPan=new double[16],rightPan=new double[16],reverbGain=new double[16],chorusGain=new double[16];
    int chorusDelay;
    void UpdateChannelMix(){
        for(int ch=0;ch<16;ch++){
            expressionGain[ch]=Expression(ch)/127.0;volumeGain[ch]=Volume(ch)/127.0*.18;
            double pan=Math.Clamp(.5+(Pan(ch)/127.0-.5)*options.Stereo,0,1);
            leftPan[ch]=Math.Sqrt(1-pan);rightPan[ch]=Math.Sqrt(pan);
            reverbGain[ch]=(overrides[ch].Reverb??channels[ch].Reverb)/127.0;
            chorusGain[ch]=(overrides[ch].Chorus??channels[ch].Chorus)/127.0;
        }
        chorusDelay=(int)(Rate*(.019+.004*Math.Sin(frame*2*Math.PI*.3/Rate)));
    }
    int channelScopePos;
    int scopePos;
    readonly double[] echoL=new double[Rate/3],echoR=new double[Rate/3], chorusL=new double[Rate/25], chorusR=new double[Rate/25];
    int effectPos,chorusPos;
    long lastEffectFrame=-1000000;
    public EngineOptions Options {get {lock(sync)return options;} set {lock(sync)options=value;}}
    public ChannelOverride[] Overrides(){lock(sync)return overrides.ToArray();}
    public void SetOverride(int ch,ChannelOverride value){lock(sync){if(overrides[ch].Drum!=value.Drum)voices.RemoveAll(v=>v.Channel==ch);overrides[ch]=value;}}
    public void ClearOverrides(){lock(sync)overrides=Enumerable.Range(0,16).Select(_=>new ChannelOverride()).ToArray();}
    public void ClearMute(){lock(sync)foreach(var c in channels)c.Muted=false;}
    public InstrumentChoice[] Instruments(){lock(sync)return presets.Choices().ToArray();}
    public void ReloadPresets(){var loaded=new Presets();lock(sync){voices.Clear();presets=loaded;}}
    public Dictionary<string,double> InstrumentValues(InstrumentChoice choice){lock(sync)return new(presets.Get(choice.Program,choice.Msb,choice.Lsb));}
    public float[] Scope(){lock(sync)return Enumerable.Range(0,scope.Length).Select(i=>scope[(scopePos+i)%scope.Length]).ToArray();}
    public VoiceView[] VoiceSnapshot(){lock(sync)return voices.OrderBy(v=>v.Slot).Select(v=>new VoiceView(v.Slot+1,v.Channel+1,v.Note,v.Released?"Release":v.Attacking?"Attack":v.Env<=v.Get("SustainLevel",.9)+.001?"Sustain":"Decay",WaveName((int)v.Get("OscWave",1)),Math.Round(Freq(v),6),(int)Math.Clamp(v.Env*v.Velocity/127.0*Effective(v.Channel).Volume/127.0*100,0,100),Effective(v.Channel).Pan)).ToArray();}
    static string WaveName(int wave)=>wave switch{0=>"Sine",1=>"Square",2=>"Ramp up",3=>"Ramp down",4=>"Triangle",5=>"Noise",_=>"Unknown"};
    Channel Effective(int i){var c=channels[i];var o=overrides[i];return new Channel{Program=o.Program??c.Program,Msb=o.Msb??c.Msb,Lsb=o.Lsb??c.Lsb,Volume=o.Volume??c.Volume,Pan=o.Pan??c.Pan,Expression=o.Expression??c.Expression,Bend=c.Bend,Mod=o.Mod??c.Mod,Reverb=o.Reverb??c.Reverb,Chorus=o.Chorus??c.Chorus,Sustain=c.Sustain,Muted=c.Muted};}
    bool Drum(int i)=>overrides[i].Drum??(i==9||channels[i].Msb==127);
    // Fast path: individual effective values avoid allocating a Channel in the audio callback.
    int Volume(int i)=>overrides[i].Volume??channels[i].Volume;
    int Expression(int i)=>overrides[i].Expression??channels[i].Expression;
    int Pan(int i)=>overrides[i].Pan??channels[i].Pan;
    MidiSong? song;
    int cursor,lastSpeakerSlot=-1,globalCursor,sectionCursor=-1,sectionRemaining;double globalTime,sectionTime;
    long frame;
    bool playing,loop=true,paused;
    double gain=.88,speed=1;
    double eventTime;
    public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(Rate,2);
    public bool HasPlaybackActivity {get {lock(sync)return !paused&&(playing||voices.Count>0);}}
    public (int Held,int Releasing,int Percussion) VoiceUsage()
    {
        lock(sync){
            if(paused)return (0,0,0);
            int held=0,releasing=0,percussion=0;
            foreach(var v in voices){if(v.Drum)percussion++;else if(v.Released)releasing++;else held++;}
            return (held,releasing,percussion);
        }
    }
    public int ActiveCount {get {lock(sync)return voices.Count;}}
    public double Progress {get {lock(sync)return song==null||song.Messages.Count==0?0:cursor/(double)song.Messages.Count;}}
    public InstrumentChoice CurrentInstrument(int ch){lock(sync){var c=Effective(ch);return new(c.Program,c.Msb,c.Lsb,presets.Name(c.Program,c.Msb,c.Lsb));}}
    public double Position {get {lock(sync)return eventTime;}}
    public double Duration {get {lock(sync)return song?.Duration??0;}}
    public bool Playing {get {lock(sync)return playing;}}
    public double Gain {get {lock(sync)return gain;} set {lock(sync)gain=Math.Clamp(value,0,1);}}
    public double Speed {get {lock(sync)return speed;} set {lock(sync)speed=Math.Clamp(value,.25,2);}}
    public bool Loop {get {lock(sync)return loop;} set {lock(sync)loop=value;}}
    public void Load(MidiSong s){lock(sync){song=s;Reset();playing=false;}}
    void Reset()
    {
        var mute=channels.Select(c=>c.Muted).ToArray();
        channels=Enumerable.Range(0,16).Select(i=>new Channel{Muted=mute[i]}).ToArray();
        voices.Clear();lastSpeakerSlot=-1;cursor=0;globalCursor=0;globalTime=0;sectionCursor=-1;sectionRemaining=0;frame=0;lastEffectFrame=-1000000;eventTime=0;paused=false;lcd.Reset();Array.Clear(echoL);Array.Clear(echoR);Array.Clear(chorusL);Array.Clear(chorusR);Array.Clear(scope);Array.Clear(channelScope);
    }
    public void Play(){lock(sync){if(song==null)return;if(eventTime>=song.Duration)Reset();paused=false;playing=true;}}
    public void Pause(){lock(sync){playing=false;paused=true;Array.Clear(channelScope);Array.Clear(scope);}}
    public void Stop(){lock(sync){playing=false;Reset();}}
    public void Panic(){lock(sync){lastEffectFrame=-1000000;voices.Clear();Array.Clear(echoL);Array.Clear(echoR);Array.Clear(chorusL);Array.Clear(chorusR);Array.Clear(scope);Array.Clear(channelScope);}}
    public void Seek(double seconds)
    {
        lock(sync){
            if(song==null)return;
            var was=playing; Reset(); seconds=Math.Clamp(seconds,0,song.Duration);
            while(cursor<song.Messages.Count&&song.Messages[cursor].Time<seconds){var m=song.Messages[cursor++];if((m.Status&0xF0) is not (0x80 or 0x90))ApplyMessage(m);}
            eventTime=seconds;playing=was&&seconds<song.Duration;
        }
    }
    public void Mute(int channel,bool value){lock(sync){channels[channel].Muted=value;if(value)voices.RemoveAll(v=>v.Channel==channel);}}
    public void Live(int status,int a,int b){lock(sync){if(paused){voices.Clear();paused=false;}Apply(status,a,b);}}
    public void LiveSystem(byte[] data){lock(sync)SystemMessage(data);}
    double AudibleLevel(Voice n)=>Math.Max(0,n.Env)*n.Velocity/127.0*Volume(n.Channel)/127.0*Expression(n.Channel)/127.0*n.Boost;
    public ChannelView[] Snapshot(bool includeWaveform=true){lock(sync)return channels.Select((raw,i)=>{
        var c=Effective(i);var v=voices.Where(v=>v.Channel==i).ToArray();
        double level=paused?0:Math.Clamp(v.Sum(AudibleLevel),0,1);
        return new ChannelView(i+1,Drum(i)?"Percussion":presets.Name(c.Program,c.Msb,c.Lsb),c.Volume,c.Pan,v.Where(n=>!n.Released).Select(n=>n.Note).Distinct().Count(),c.Muted,c.Expression,c.Bend,c.Mod,c.Reverb,c.Chorus,Drum(i),level,overrides[i],includeWaveform?Enumerable.Range(0,128).Select(j=>channelScope[i,(channelScopePos+j)%128]).ToArray():Array.Empty<float>(),paused?Array.Empty<double>():v.Select(n=>Math.Clamp(AudibleLevel(n),0,1)).ToArray(),raw.Aftertouch,BendScale(c.Bend)*(raw.BendSemitones<0?options.BendRange:raw.BendSemitones+raw.BendCents),ModWave(frame/(double)Rate*options.ModSpeed)*options.ModDepth*c.Mod/127.0);
    }).ToArray();}
    void SystemMessage(byte[] bytes)
    {
        lcd.Handle(bytes,eventTime);
        int start=bytes.Length>0&&bytes[0]==0xf0?1:0;
        if(bytes.Length-start>=4){
            var b=bytes.AsSpan(start);
            bool gm=b[0]==0x7e&&b[2]==0x09&&(b[3] is 1 or 2 or 3);
            bool gs=b.Length>=8&&b[0]==0x41&&b[2]==0x42&&b[3]==0x12&&b[4]==0x40&&b[5]==0&&b[6]==0x7f&&b[7]==0;
            bool xg=b.Length>=7&&b[0]==0x43&&b[2]==0x4c&&b[3]==0&&b[4]==0&&b[5]==0x7e&&b[6]==0;
            if(gm||gs||xg){var mute=channels.Select(c=>c.Muted).ToArray();channels=Enumerable.Range(0,16).Select(i=>new Channel{Muted=mute[i]}).ToArray();voices.Clear();}
        }
    }
    void ApplyMessage(MidiMessage m){if(m.Status is 0xf0 or 0xf7){if(m.Data!=null)SystemMessage(m.Data);}else if(m.Status>=0x80&&m.Status<0xf0)Apply(m.Status,m.A,m.B);}
    void Apply(int status,int a,int b)
    {
        int ch=status&15;var c=channels[ch];a=Math.Clamp(a,0,127);b=Math.Clamp(b,0,127);
        switch(status&240)
        {
            case 0x90 when b>0:
                if(c.Muted)break;
                if(c.Mono)voices.RemoveAll(v=>v.Channel==ch);
                foreach(var old in voices)if(old.Channel==ch&&old.Note==a&&!old.Released){old.Held=false;old.Released=true;}
                var o=overrides[ch];var p=presets.Get(o.Program??c.Program,o.Msb??c.Msb,o.Lsb??c.Lsb);int pitch=a;bool drum=Drum(ch);
                if(drum){var map=presets.DrumMap(a);pitch=map.note;
                    if(map.tone!=null)p=presets.Get(map.tone.Program,map.tone.Msb,map.tone.Lsb);
                    else{bool tonal=pitch is 35 or 36 or 41 or 43 or 45 or 47 or 48 or 50 or 67 or 68 or 80 or 81;bool longDecay=pitch is 46 or 49 or 51 or 57 or 59;
                        p=new(){["OscWave"]=options.RetroPercussion&&(pitch is 35 or 36)?1:tonal?0:5,["AttackStart"]=1,["DecaySpeed"]=longDecay?.998:tonal?.985:.96,["DecayStyle"]=0,["SustainLevel"]=0,["ReleaseSpeed"]=longDecay?.998:.97,["NoiseBaseFreq"]=options.RetroPercussion&&(pitch is 38 or 40)?3800:0,["LPUsing"]=options.RetroPercussion&&(pitch is 35 or 36)?0:1,["LPFreqMax"]=tonal?1500:7000};
                        if(pitch is 35 or 36)pitch=36;else if(pitch is 80 or 81)pitch=96;
                    }
                }
                int start=c.Portamento&&!drum&&c.LastNote>=0?c.LastNote:pitch;
                void AddOscillator(double multiplier,double relativeVelocity)
                {
                    while(voices.Count>=Math.Clamp(options.Polyphony,1,256)){
                        int victim=-1;double quietest=double.PositiveInfinity;
                        for(int i=0;i<voices.Count;i++){
                            var n=voices[i];if(!n.Released&&!n.Drum)continue;
                            double volume=AudibleLevel(n);if(volume<quietest){quietest=volume;victim=i;}
                        }
                        voices.RemoveAt(victim<0?0:victim);
                    }
                    Span<bool> usedSlots=stackalloc bool[256];usedSlots.Clear();
                    foreach(var existing in voices)usedSlots[existing.Slot]=true;
                    int slot=0;while(slot<255&&usedSlots[slot])slot++;
                    var v=new Voice{Channel=ch,Note=a,PitchNote=pitch,Slot=slot,StartNote=start,FrequencyMultiplier=multiplier,
                        PortaDuration=c.Portamento?Math.Pow(c.PortamentoTime/127.0,2)*.5:0,
                        Detune=drum?0:(random.NextDouble()*2-1)*options.Detune,Velocity=Math.Clamp((int)Math.Round(b*relativeVelocity),1,127),
                        P=p,Env=Math.Clamp(p.GetValueOrDefault("AttackStart",1),0,1),Attacking=p.GetValueOrDefault("AttackStart",1)<1,Drum=drum};
                    v.Prepare();v.UpdateEnvelopeTiming(options.AttackChanges?c.AttackTime:64,options.DecayChanges?c.DecayTime:64,options.ReleaseChanges?c.ReleaseTime:64);voices.Add(v);
                }
                AddOscillator(1,1);
                if(options.MultiOsc&&p.GetValueOrDefault("MultiNote1")>0){
                    AddOscillator(p["MultiNote1"],p.GetValueOrDefault("MultiVol1",.75));
                    if(p.GetValueOrDefault("MultiNote2")>0)AddOscillator(p["MultiNote2"],p.GetValueOrDefault("MultiVol2",.75));
                }
                c.LastNote=pitch;
                break;
            case 0x80:case 0x90:
                foreach(var v in voices)if(v.Channel==ch&&v.Note==a&&!v.Released&&!v.Drum){v.Held=c.Sustain;v.Released=!c.Sustain;}break;
            case 0xC0:c.Program=a;break;case 0xD0:c.Aftertouch=a;break;
            case 0xE0:c.Bend=a|(b<<7);break;
            case 0xB0:
                switch(a){
                    case 5:c.PortamentoTime=b;break;case 65:c.Portamento=b>=64;break;
                    case 126:c.Mono=true;voices.RemoveAll(v=>v.Channel==ch);break;case 127:c.Mono=false;voices.RemoveAll(v=>v.Channel==ch);break;
                    case 101:c.RpnMsb=b;c.NrpnMsb=c.NrpnLsb=127;break;case 100:c.RpnLsb=b;c.NrpnMsb=c.NrpnLsb=127;break;
                    case 98:c.NrpnLsb=b;c.RpnMsb=c.RpnLsb=127;break;case 99:c.NrpnMsb=b;c.RpnMsb=c.RpnLsb=127;break;
                    case 72:case 73:case 75:case 76:case 77:case 78:ApplySynthesisController(ch,a,b);break;
                    case 6:c.DataMsb=b;UpdateRpn(ch,c);break;case 38:c.DataLsb=b;UpdateRpn(ch,c);break;
                    case 0:c.Msb=b;break;case 32:c.Lsb=b;break;case 1:c.Mod=b;break;
                    case 91:c.Reverb=b;break;case 93:c.Chorus=b;break;case 7:c.Volume=b;break;case 10:c.Pan=b;break;case 11:c.Expression=b;break;
                    case 64:c.Sustain=b>=64;if(!c.Sustain)foreach(var v in voices.Where(v=>v.Channel==ch&&v.Held)){v.Held=false;v.Released=true;}break;
                    case 120:voices.RemoveAll(v=>v.Channel==ch);break;
                    case 121:c.Bend=8192;c.Expression=127;c.Mod=0;c.Pan=64;c.Aftertouch=0;c.Sustain=false;c.Portamento=false;c.PortamentoTime=40;c.RpnMsb=c.RpnLsb=c.NrpnMsb=c.NrpnLsb=127;c.AttackTime=c.DecayTime=c.ReleaseTime=c.VibratoRate=c.VibratoDepth=c.VibratoDelay=64;foreach(var voice in voices.Where(v=>v.Channel==ch))voice.UpdateEnvelopeTiming(64,64,64);foreach(var v in voices.Where(v=>v.Channel==ch&&v.Held)){v.Held=false;v.Released=true;}break;
                    case 123:case 124:case 125:foreach(var v in voices.Where(v=>v.Channel==ch&&!v.Released)){v.Held=c.Sustain&&!v.Drum;v.Released=!v.Held;}break;
                }break;
        }
    }
    void ApplySynthesisController(int ch,int cc,int value)
    {
        var c=channels[ch];
        switch(cc){
            case 72:if(options.ReleaseChanges)c.ReleaseTime=value;break;
            case 73:if(options.AttackChanges)c.AttackTime=value;break;
            case 75:if(options.DecayChanges)c.DecayTime=value;break;
            case 76:if(options.ModSpeedChanges)c.VibratoRate=value;break;
            case 77:if(options.AutoModChanges&&options.Modulation)c.VibratoDepth=value;break;
            case 78:if(options.AutoModChanges)c.VibratoDelay=value;break;
        }
        if(cc is 72 or 73 or 75)foreach(var v in voices.Where(v=>v.Channel==ch))v.UpdateEnvelopeTiming(c.AttackTime,c.DecayTime,c.ReleaseTime);
    }
    void UpdateRpn(int ch,Channel c){
        if(c.NrpnMsb==1){
            int cc=c.NrpnLsb switch{8=>76,9=>77,10=>78,99=>73,100=>75,102=>72,_=>0};
            if(cc!=0)ApplySynthesisController(ch,cc,c.DataMsb);
            return;
        }
        if(c.RpnMsb!=0)return;
        if(c.RpnLsb==0&&options.PitchBend){c.BendSemitones=Math.Min(24,c.DataMsb);c.BendCents=Math.Min(99,c.DataLsb)/100.0;}
        else if(c.RpnLsb==1&&options.Tuning)c.FineTune=(((c.DataMsb<<7)|c.DataLsb)-8192)/8192.0;
        else if(c.RpnLsb==2&&options.Tuning)c.CoarseTune=c.DataMsb-64;
    }
    void Events()
    {
        if(!playing||song==null)return;
        int budget=256;
        while(budget-->0&&cursor<song.Messages.Count&&song.Messages[cursor].Time<=eventTime){
            var m=song.Messages[cursor++];ApplyMessage(m);MessagePlayed?.Invoke(m);
            if((m.Status&0xf0)==0xb0){
                if(options.GlobalLoop&&(m.A==111||m.A==118||options.ZunLoops&&m.A==2)){globalCursor=cursor;globalTime=m.Time;}
                if(options.SectionLoop&&(!options.SectionRequiresLoop||loop)&&m.A==116){sectionCursor=cursor;sectionTime=m.Time;sectionRemaining=m.B==0?-1:m.B;}
                if(options.SectionLoop&&(!options.SectionRequiresLoop||loop)&&m.A==117&&sectionCursor>=0&&sectionRemaining!=0&&m.Time>sectionTime){
                    if(sectionRemaining>0)sectionRemaining--;voices.Clear();cursor=sectionCursor;eventTime=sectionTime;return;
                }
                if(options.GlobalLoop&&loop&&(m.A==119||options.ZunLoops&&m.A==4)&&m.Time>globalTime){
                    voices.Clear();PlaybackEnded?.Invoke();cursor=globalCursor;eventTime=globalTime;return;
                }
            }
        }
        // Do not drop a due note-off when a dense event burst spans samples.
        if(cursor<song.Messages.Count&&song.Messages[cursor].Time<=eventTime)return;
        if(eventTime>=song.Duration){
            if(loop&&song.Duration>0){PlaybackEnded?.Invoke();if(options.GlobalLoop&&globalCursor>0&&globalTime<song.Duration){voices.Clear();cursor=globalCursor;eventTime=globalTime;}else Reset();return;}
            playing=false;foreach(var v in voices){v.Released=true;v.Held=false;}PlaybackEnded?.Invoke();
        }
    }
    double ModulationAt(Voice v)
    {
        var c=channels[v.Channel];
        double manual=(overrides[v.Channel].Mod??c.Mod)/127.0;
        double speedScale=c.VibratoRate<=64?Math.Pow(4,(c.VibratoRate-64)/64.0):Math.Pow(3,(c.VibratoRate-64)/63.0);
        double depth=c.VibratoDepth<=64?v.AutoDepth*c.VibratoDepth/64.0:v.AutoDepth+3*Math.Pow((c.VibratoDepth-64)/63.0,2);
        double delay=c.VibratoDelay<=64?v.AutoDelay*Math.Pow(c.VibratoDelay/64.0,2):v.AutoDelay+2.5*(c.VibratoDelay-64)/63.0;
        double fade=delay<=0?1:Math.Clamp((v.Age-delay)/delay,0,1);
        return ModWave(v.Age*options.ModSpeed*speedScale)*options.ModDepth*(manual+depth*fade);
    }
    double Freq(Voice v,bool allowDetune=true)
    {
        var c=channels[v.Channel];
        double pitch=options.Portamento&&v.PortaDuration>0&&v.Age<v.PortaDuration?v.StartNote+(v.PitchNote-v.StartNote)*v.Age/v.PortaDuration:v.PitchNote;
        return 440*v.FrequencyMultiplier*Math.Pow(2,(pitch-69+(allowDetune?v.Detune:0)+(options.Tuning?c.CoarseTune+c.FineTune:0)+(BendScale(c.Bend)*(c.BendSemitones<0?options.BendRange:c.BendSemitones+c.BendCents))+ModulationAt(v)*v.ModPitch)/12);
    }
    double BendScale(int bend){double x=(bend-8192)/8192.0;return options.ExponentialBend?Math.Sign(x)*x*x:x;}
    double ModWave(double phase){
        static double Wave(int shape,double p){p-=Math.Floor(p);return shape switch{1=>p<.5?1:-1,2=>p*2-1,3=>1-p*2,4=>1-4*Math.Abs(p-.5),5=>Math.Cos(Math.PI*p),_=>Math.Sin(2*Math.PI*p)};}
        var a=Wave(options.ModShape1,phase);return options.ModShape2Enabled?a*(1-options.ModMix)+Wave(options.ModShape2,phase+options.ModOffset)*options.ModMix:a;
    }
    const int SineSize=4096;
    static readonly double[] sine=Enumerable.Range(0,SineSize+1).Select(i=>Math.Sin(2*Math.PI*i/SineSize)).ToArray();
    static double Sine(double p){double x=p*SineSize;int i=Math.Min(SineSize-1,(int)x);return sine[i]+(sine[i+1]-sine[i])*(x-i);}
    static double Shape(int wave,double p)=>wave switch{0=>Sine(p),1=>p<.5?1:-1,2=>2*p-1,3=>1-2*p,4=>1-4*Math.Abs(p-.5),_=>0};
    static double Advance(double phase,double frequency){double next=phase+frequency/Rate;return next>=1?next-1:next;}
    void Envelope(Voice v)
    {
        if(v.Released||v.Drum&&v.Age>.25){v.ReleaseAge+=1.0/Rate;v.Env=v.ReleaseLinear?v.Env-v.ReleaseFactor:v.Env*v.ReleaseFactor;}
        else if(v.Attacking){
            v.Env=v.AttackLinear?Math.Min(1,v.Env+v.AttackFactor):Math.Min(1,Math.Max(v.Env,.0001)*v.AttackFactor);
            if(v.Env>=.99999){v.Env=1;v.Attacking=false;}
        }else{
            v.Env=v.DecayStyle switch{1=>Math.Max(v.Sustain,v.Env-v.DecayFactor),2=>v.Sustain+(v.Env-v.Sustain)*v.DecayFactor,_=>Math.Max(v.Sustain,v.Env*v.DecayFactor)};
        }
        v.Age+=1.0/Rate;
    }
    // Update modulation and filter coefficients at a sub-millisecond control
    // rate rather than doing pow/sin/cos/exp and hash lookups per audio sample.
    void UpdateVoiceDSP(Voice v)
    {
        v.CachedHz=Math.Clamp(Freq(v),.1,Rate*.49);
        v.Tremolo=Math.Max(0,1+ModulationAt(v)*v.ModVolume);
        if(!options.Filters||!v.UseFilter)return;
        double cutoff=(v.FilterEnvelope?v.FilterMin+(v.FilterMax-v.FilterMin)*v.Env*v.FilterVelocity:v.FilterMax*v.FilterVelocity)+v.FilterTrack*v.CachedHz;
        cutoff=Math.Clamp(cutoff,20,20000);
        double w=2*Math.PI*cutoff/Rate,cos=Math.Cos(w),alpha=Math.Sin(w)/(2*v.FilterQ),a0=1+alpha;
        v.B0=(1-cos)/(2*a0);v.B1=2*v.B0;v.B2=v.B0;
        v.A1=-2*cos/a0;v.A2=(1-alpha)/a0;
    }
    void Step(bool sound,out float left,out float right)
    {
        if(paused){left=right=0;scope[scopePos]=0;scopePos=(scopePos+1)%scope.Length;return;}
        Events();double l=0,r=0,revL=0,revR=0,choL=0,choR=0;bool collect=sound&&frame%4==0;if(sound){if((frame&31)==0)UpdateChannelMix();Array.Clear(channelMix);Array.Clear(distortionLevels);}
        for(int i=voices.Count-1;i>=0;i--){
            var v=voices[i];Envelope(v);
            if(!double.IsFinite(v.Env)||v.ReleaseAge>=20||v.Env<.0004&&(v.Released||v.Age>.03)){voices.RemoveAt(i);continue;}
            if(!sound)continue;
            if(v.CachedHz==0||(frame&31)==0)UpdateVoiceDSP(v);
            double hz=v.CachedHz;int wave=v.Wave;double sample;
            if(wave==5){
                // NoiseBaseFreq is the pitch at which noise updates at 44.1 kHz.
                double ratio=v.NoiseBase>0?Math.Min(1,hz/v.NoiseBase):1;
                v.NoisePhase+=ratio;if(v.NoisePhase>=1){v.NoisePhase%=1;v.Noise=random.NextDouble()*2-1;}sample=v.Noise;
            }else{v.Phase=Advance(v.Phase,hz);sample=Shape(wave,v.Phase);}
            if(options.Glitches){if(!v.SampleInitialized||(frame&3)==0){v.HeldSample=sample;v.SampleInitialized=true;}sample=v.HeldSample;}
            sample*=v.Env*(v.Velocity/127.0)*expressionGain[v.Channel]*v.Boost*v.Tremolo;
            if(options.Filters&&v.UseFilter){
                double filtered=v.B0*sample+v.Z1;
                v.Z1=v.B1*sample-v.A1*filtered+v.Z2;v.Z2=v.B2*sample-v.A2*filtered;
                sample=filtered;
            }
            if(!double.IsFinite(sample)){sample=0;v.Z1=v.Z2=0;}
            channelMix[v.Channel]+=sample;
            distortionLevels[v.Channel]=v.Distortion;distortionAfter[v.Channel]=v.DistAfter;
        }
        if(sound)for(int ch=0;ch<16;ch++){
            double sample=channelMix[ch];if(sample==0)continue;
            if(distortionLevels[ch]>0)sample=Math.Tanh(sample/Math.Max(.01,1-distortionLevels[ch]))*distortionAfter[ch];
            // Expression is before distortion, volume after it, as in Rev134.
            sample*=volumeGain[ch];
            channelMix[ch]=sample;
            double sl=sample*leftPan[ch],sr=sample*rightPan[ch];
            l+=sl;r+=sr;
            if(options.Effects){double rv=reverbGain[ch],chMix=chorusGain[ch];revL+=sl*rv;revR+=sr*rv;choL+=sl*chMix;choR+=sr*chMix;}
        }
        if(sound&&options.Effects){
            if(Math.Abs(revL)+Math.Abs(revR)+Math.Abs(choL)+Math.Abs(choR)>1e-9)lastEffectFrame=frame;
            double el=echoL[effectPos],er=echoR[effectPos];echoL[effectPos]=revL+er*.32;echoR[effectPos]=revR+el*.32;
            l+=el*.32;r+=er*.32;effectPos=(effectPos+1)%echoL.Length;
            int delay=chorusDelay;
            int read=(chorusPos-delay+chorusL.Length)%chorusL.Length;
            l+=chorusL[read]*.5;r+=chorusR[read]*.5;chorusL[chorusPos]=choL;chorusR[chorusPos]=choR;chorusPos=(chorusPos+1)%chorusL.Length;
        }
        if(collect){for(int i=0;i<16;i++)channelScope[i,channelScopePos]=(float)Math.Tanh(channelMix[i]);channelScopePos=(channelScopePos+1)%128;}
        if(playing)eventTime+=speed/Rate;
        frame++;
        left=(float)Math.Tanh(l*gain);right=(float)Math.Tanh(r*gain);if(options.Mix8Bit){left=MathF.Round(left*127)/127;right=MathF.Round(right*127)/127;}if(sound){scope[scopePos]=(left+right)/2;scopePos=(scopePos+1)%scope.Length;}
    }
    public int Read(float[] buffer,int offset,int count)
    {
        // Bound the time the render thread holds the state lock. GUI and live MIDI
        // can observe state without waiting on an entire large buffer.
        for(int block=0;block<count;block+=512){
            int end=Math.Min(count,block+512);
            lock(sync){
                if(paused||(!playing&&voices.Count==0&&(!options.Effects||frame-lastEffectFrame>Rate*8))){
                    Array.Clear(buffer,offset+block,end-block);
                    if(!paused){Array.Clear(scope);Array.Clear(channelScope);}

                }else for(int i=block;i+1<end;i+=2){Step(true,out var l,out var r);buffer[offset+i]=l;buffer[offset+i+1]=r;}
            }
        }
        if((count&1)!=0)buffer[offset+count-1]=0;
        return count;
    }
    public bool TryReadDisplay(Action read){
        if(!Monitor.TryEnter(sync))return false;
        try{read();return true;}finally{Monitor.Exit(sync);}
    }
    public (double Frequency,int Count) SpeakerStep(int frames,double minimum,double cutoff)
    {
        lock(sync){
            if(paused)return (0,0);
            for(int i=0;i<frames;i++)Step(false,out _,out _);
            // Rev134 cycles over allocated sound channels, not sorted pitches.
            // Match the actual PIT interval when eliminating duplicate tones.
            var seen=new HashSet<int>();
            double firstHz=0,nextHz=0;int firstSlot=-1,nextSlot=-1;
            foreach(var v in voices.OrderBy(v=>v.Slot)){
                if(v.Drum||(options.SpeakerEnvelope?v.Env:1)*(options.SpeakerVolume?Volume(v.Channel)/127.0:1)*(options.SpeakerExpression?Expression(v.Channel)/127.0:1)<cutoff)continue;
                var hz=PitMath.Fold(Freq(v,false) * 2,minimum);
                int divisor=PitMath.Divisor(hz);if(divisor==0||!seen.Add(divisor))continue;
                if(firstSlot<0){firstSlot=v.Slot;firstHz=hz;}
                if(nextSlot<0&&v.Slot>lastSpeakerSlot){nextSlot=v.Slot;nextHz=hz;}
            }
            if(seen.Count==0||gain==0){lastSpeakerSlot=-1;return (0,0);}
            if(nextSlot<0){nextSlot=firstSlot;nextHz=firstHz;}
            lastSpeakerSlot=nextSlot;
            return (nextHz,seen.Count);
        }
    }
}
