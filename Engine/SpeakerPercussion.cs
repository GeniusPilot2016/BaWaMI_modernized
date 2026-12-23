namespace Bawami.Engine;

// Percussion setup/updates recovered from Rev134 x86 executable:
// 0x49B8E0 (initialization), 0x49C2C0 (1 ms envelope update),
// 0x499E90 (PC speaker selection and noise generation).
internal static class SpeakerPercussion
{
    internal static bool Supported(int key) => key is
        35 or 36 or 38 or 39 or 40 or 41 or 42 or 43 or 44 or 45 or 46 or
        47 or 48 or 49 or 50 or 51 or 53 or 55 or 57 or 59 or 67 or 68 or
        69 or 70 or 80 or 81 or 82;
    internal static bool IsNoise(int key) => key is
        38 or 39 or 40 or 42 or 44 or 46 or 49 or 51 or 53 or 55 or
        57 or 59 or 69 or 70 or 82;

    // The original speaker selection explicitly skips these four long cymbals.
    // Some of the sound-card drums have no corresponding native PC speaker sound.
    internal static bool SpeakerSupported(int key)=>Supported(key)&&key is not (46 or 51 or 53 or 59);
    // These negative values are instructions to the output code; they are not counts of playing notes.
    internal const int DirectNoise = -2;
    internal const int PitchedDrum = -1;
    internal const float EndEnvelope=.003f;
    internal const float VolumeFactor=0.0694444477558136f;

    internal static float InitialEnvelope(int key,bool retro,float velocity)=>
        key switch{
            35 or 36=>retro?6.5f:8f,
            38 or 40=>retro?4.6f:3.6f,
            39=>4.5f,
            41 or 43 or 45 or 47 or 48 or 50=>(float)(3.5+.25*velocity),
            46=>2.3f,51 or 59=>1.62f,67 or 68 or 69 or 70=>2.1f,
            80 or 81=>1.5f,82=>1.05f,_=>2.7f
        };
    internal static float AdvanceEnvelope(int key,bool retro,float e)=>
        key switch{
            35=>(float)(e*(retro ? .965f : .9824f)),36=>(float)(e*(retro ? .958f : .9735f)),
            38=>(float)(e*.99f),40=>(float)(e*.985f),
            39 or 44=>(float)(e-.048f),42=>(float)(e-.0765f),
            41 or 43 or 45 or 47 or 48 or 50=>(float)(e*.983f),
            46=>(float)(e-.00540074),49 or 57=>(float)(e*.9972f),
            51 or 59=>(float)(e/(e/120.0+1.002f)),
            53=>(float)(e/(e/90.0+1.002f)),55=>(float)(e/(e/150.0+1.0023f)),
            67 or 68 or 70=>(float)(e*.94f),69=>(float)(e-.04f),
            80=>(float)(e-.05f),81=>(float)(e-.004755f),82=>(float)(e-.02f),
            _=>0
        };
    internal static float AmplitudeEnvelope(int key,float e,float random)=>
        (key switch{39=>random*e,69=>2.3f-e,82=>1.05f-e,_=>e})*VolumeFactor;

    // 0x4E0730 clamps Hz before VB rounding, then divides as integers.
    internal static int PercussionDivisor(double hz)=>!double.IsFinite(hz)||hz<=0
        ?0:1193182/(int)Math.Round(Math.Clamp(hz,19,32000));

    // The PIT holds a square wave at full volume until stopped. For bells,
    // triangles and wooden strikes, drive bit 1 directly so the hit can decay.
    // Keep this decision independent of the NAudio oscillator type.
    internal static int SpeakerKey(int nativeKey,int note,InstrumentChoice? tone)
    {
        if(nativeKey>=0)return nativeKey;
        return (note,tone) switch{
            (75 or 76 or 77,{ Program:115, Msb:0, Lsb:0 })=>note,
            (37 or 85,{ Program:115, Msb:8, Lsb:1 })=>note,
            (54 or 83,{ Program:113, Msb:16, Lsb:3 })=>note,
            _=>-1
        };
    }

    internal static bool IsImpact(int key)=>key is 37 or 54 or 67 or 68 or 75 or 76 or 77 or 80 or 81 or 83 or 85;
    internal const int ImpactRate=8600;
    // Release priority before the tail becomes inaudible, even at zero cutoff.
    internal static double ImpactDuration(int key)=>key switch{
        37 or 85=>.026,54 or 83=>.060,67 or 68=>.034,75=>.017,
        76 or 77=>.026,80=>.025,81=>.190,_=>0
    };

    // One-bit approximation of a strike. Two inharmonic resonances and a
    // short noisy attack avoid a constant carrier. Time is measured from
    // note-on, so yielding to another voice cannot restart the attack.
    internal static bool ImpactGate(int key,double age,double pitch,double velocity,ref uint seed)
    {
        double ms=age*1000;
        var (low,high,decayMs,texture)=key switch{
            67 or 68=>(pitch*.56,pitch,8.0,.28),
            80 or 81=>(pitch*.63,pitch,key==80?6.0:52.0,.40),
            75 or 76 or 77=>(pitch,pitch*1.79,key==75?4.0:6.0,.22),
            37 or 85=>(820.0,1400.0,6.0,.65),
            54 or 83=>(1670.0,3110.0,14.0,1.0),
            _=>throw new ArgumentOutOfRangeException(nameof(key))
        };
        double level=Math.Exp(-ms/decayMs)*(.4+.6*velocity);
        double phase=2*Math.PI*age;
        double ring=.56*Math.Sin(low*phase)+.44*Math.Sin(high*phase);
        double mix=texture+(1-texture)*Math.Exp(-ms/1.8);
        double density=level*(.43+.42*(1-mix)*ring);
        return NextVbRandom(ref seed)<density;
    }

    internal static double NoiseRate(int key,double sampleRate)=>key switch{
        38=>3200,40=>3900,39=>5000,42 or 44=>6150,49=>6200,57=>7800,
        69 or 70 or 82=>8600,_=>Math.Clamp(sampleRate*.25,1,8600)
    };
    internal static double GateProbability(float envelope)=>Math.Min(.5,envelope*.1f+.05f);
    internal static float NextVbRandom(ref uint state)
    {
        // VB6 Rnd: 24-bit LCG. The original runtime's session seed is unknown.
        state=unchecked(state*1140671485u+12820163u)&0xffffff;
        return state/16777216f;
    }
}
