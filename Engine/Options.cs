namespace Bawami.Engine;
public sealed record EngineOptions
{
    public SafetyOptions Safety {get;init;}=new();
    // This is the number of sound voices, not the number of MIDI channels.
    public int Polyphony {get;init;}=24;
    public bool Mix8Bit {get;init;}
    public double ModDepth {get;init;}=1;
    public double ModSpeed {get;init;}=6;
    public bool SectionRequiresLoop {get;init;}=true;
    public bool ExponentialBend {get;init;}
    public bool Portamento {get;init;}=true;
    public bool Filters {get;init;}=true;
    public bool MultiOsc {get;init;}=true;
    public bool PitchBend {get;init;}=true;
    public bool Modulation {get;init;}=true;
    public bool ModSpeedChanges {get;init;}=true;
    public bool AutoModChanges {get;init;}=true;
    public bool AttackChanges {get;init;}=true;
    public bool DecayChanges {get;init;}=true;
    public bool ReleaseChanges {get;init;}=true;
    public bool ZunLoops {get;init;}
    public bool Glitches {get;init;}
    public bool Effects {get;init;}=true;
    public double Stereo {get;init;}=1;
    public double BendRange {get;init;}=2;
    public bool SpeakerVolume {get;init;}
    public bool SpeakerExpression {get;init;}
    public bool SpeakerEnvelope {get;init;}=true;
    public double Detune {get;init;}=.04;
    public bool GlobalLoop {get;init;}=true;
    public bool SectionLoop {get;init;}=true;
    public bool MasterTuning {get;init;}=true;
    public bool ScaleTuning {get;init;}=true;
    public bool SingleTuning {get;init;}=true;
    public bool BulkTuning {get;init;}=true;
    public int DefaultReverb {get;init;}=32;
    public int DefaultChorus {get;init;}
    public bool Tuning {get;init;}=true;
    public bool RetroPercussion {get;init;}
    public int ModShape1 {get;init;}=5;
    public int ModShape2 {get;init;}
    public bool ModShape2Enabled {get;init;}
    public double ModMix {get;init;}=0;
    public double ModOffset {get;init;}
}
public sealed record InstrumentChoice(int Program,int Msb,int Lsb,string Name)
{
    public override string ToString()=> $"{Program:D3}  {Name}" + (Msb!=0||Lsb!=0?$" ({Msb:D3}/{Lsb:D3})":"");
}
public sealed record VoiceView(int Voice,int Channel,int Note,string Stage,string Wave,double Frequency,int Level,int Pan,double SampleRate=0,double Cutoff=0);
public sealed record ChannelOverride(int? Program=null,int? Msb=null,int? Lsb=null,bool? Drum=null,
    int? Volume=null,int? Expression=null,int? Pan=null,int? Mod=null,int? Reverb=null,int? Chorus=null);
