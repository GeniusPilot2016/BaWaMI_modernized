namespace Bawami.Engine;

public sealed partial class Synth
{
    // Numeric drum parameters are recovered from the supplied Rev134 executable.
    // FMOD oscillator sampling, filter implementation and pan law remain
    // NAudio-side reconstructions, not a claim of identical PCM bytes.
    struct DrumSound
    {
        public int Position, Pan, Millisecond;
        public float RawEnvelope, Strike;
        public double BaseHz, SampleRate, SampleClock, Amplitude, Cutoff, Q;
        public double Left, Right, Pitch, SecondaryB0,SecondaryB1,SecondaryB2,SecondaryA1,SecondaryA2,SecondaryZ1,SecondaryZ2;
        public uint Seed;
    }

    // Rev134 0x4B2CD0: the same exponential curve is used for note
    // velocity, CC7 and CC11. Keep the lookup out of the sample loop.
    static readonly float[] DrumGains=BuildDrumGains();
    // Calculate the little volume table once, instead of doing the same sums for every cymbal hit.
    static float[] BuildDrumGains()
    {
        const float slope=.67f;
        float divisor=(float)(Math.Exp(slope)-1);
        var table=new float[128];
        for(int i=0;i<table.Length;i++)
            table[i]=(float)((Math.Exp((double)(i/127f)*slope)-1)/divisor);
        return table;
    }
    static float DrumGain(int value)=>DrumGains[Math.Clamp(value,0,127)];

    // Only this group goes through the note-frequency routine at 0x49BD72.
    static bool UsesNotePitch(int key)=>key is 42 or 44 or 46 or 49 or 55 or 57;

    static bool Tom(int key)=>key is 41 or 43 or 45 or 47 or 48 or 50;
    // Set up the transient and oscillator for this particular hit; drums are quite a varied bunch.
    static void StartDrum(Voice v,bool retro,int pan,uint seed,double stereo,ref uint vbSeed)
    {
        int key=v.DrumKey;
        ref var d=ref v.Sound;
        d.Pan=pan;
        double position=Math.Clamp(.5+(pan/127.0-.5)*stereo,0,1);
        d.Left=Math.Sqrt(1-position);d.Right=Math.Sqrt(position);
        d.Seed=seed|1u;
        d.Strike=DrumGain(v.Velocity);
        d.RawEnvelope=SpeakerPercussion.InitialEnvelope(key,retro,d.Strike);
        d.Millisecond=0;
        d.BaseHz=245;d.SampleRate=Rate;d.Q=1;v.Wave=5;
        double target=245;
        switch(key){
            case 35:case 36:
                v.Wave=1;d.BaseHz=key==35?300:380;target=d.BaseHz;
                if(!retro){d.Cutoff=400;d.Q=.5;}break;
            case 41:case 43:case 45:case 47:case 48:case 50:
                v.Wave=1;d.BaseHz=key switch{41=>250,43=>285,45=>330,47=>410,48=>500,_=>600};
                target=d.BaseHz;d.Cutoff=11000;d.Q=1;break;
            case 38:case 40:
                d.BaseHz=490;target=key==38?150:180;
                if(retro)target=key==38?33+SpeakerPercussion.NextVbRandom(ref vbSeed)*.5:36+SpeakerPercussion.NextVbRandom(ref vbSeed)*.5;
                d.Cutoff=key==38?250:390;d.Q=key==38?3:4;break;
            case 39:d.BaseHz=490;target=120;d.Cutoff=1000;d.Q=3;break;
            case 42:case 44:case 46:d.Cutoff=8000;d.Q=2;break;
            case 49:case 57:break;
            case 55:d.Cutoff=1350;d.Q=5;break;
            case 51:case 59:case 53:
                d.BaseHz=490;target=250;
                d.Cutoff=key==53?1800:key==51?3700:4200;d.Q=key==53?4:key==51?2.1f:2;break;
            case 67:case 68:
                v.Wave=3;d.BaseHz=14000;target=key==67?2750:2000;break;
            case 69:case 70:case 82:
                d.Cutoff=9500;d.Q=key==69?.5:key==70?4:3;break;
            case 80:case 81:
                v.Wave=0;d.BaseHz=18000;target=2900;break;
            default:throw new ArgumentOutOfRangeException(nameof(key));
        }
        if(UsesNotePitch(key)){
            float noteHz=(float)(440*Math.Pow(2,(key-69)/12.0));
            target=(float)(noteHz*d.Pitch);
        }
        d.SampleRate=(float)((float)(Rate/d.BaseHz)*target);
        v.CachedHz=target;
        d.Amplitude=SpeakerPercussion.AmplitudeEnvelope(key,d.RawEnvelope,key==39?SpeakerPercussion.NextVbRandom(ref vbSeed):1);
        v.Env=d.Amplitude;
        v.Boost=1;v.UseFilter=d.Cutoff>0;v.Attacking=false;
        if(v.UseFilter)DrumFilter(v,d.Cutoff);
        if(key==55){
            // Independent 10500 Hz / 1.5 secondary LP configured by 0x49C04B.
            double w=2*Math.PI*10500/Rate,c=Math.Cos(w),a=Math.Sin(w)/3;
            d.SecondaryB0=d.SecondaryB2=(1-c)/(2*(1+a));d.SecondaryB1=2*d.SecondaryB0;
            d.SecondaryA1=-2*c/(1+a);d.SecondaryA2=(1-a)/(1+a);
        }
    }

    static void DrumFilter(Voice v,double hz)
    {
        v.CutoffHz=hz;
        double w=2*Math.PI*hz/Rate,c=Math.Cos(w),a=Math.Sin(w)/(2*v.Sound.Q);
        // Noise uses the high-pass DSP at voice +0x14. Kicks and toms
        // use the low-pass at +0x18. Splash uses both in series.
        if(SpeakerPercussion.IsNoise(v.DrumKey)){
            v.B0=v.B2=(1+c)/(2*(1+a));v.B1=-2*v.B0;
        }else{
            v.B0=v.B2=(1-c)/(2*(1+a));v.B1=2*v.B0;
        }
        v.A1=-2*c/(1+a);v.A2=(1-a)/(1+a);
    }

    static void DrumTick(Voice v,EngineOptions options,ref uint vbSeed)
    {
        ref var d=ref v.Sound;
        int key=v.DrumKey;
        float e=d.RawEnvelope=SpeakerPercussion.AdvanceEnvelope(key,v.RetroHit,d.RawEnvelope);
        if(e<=SpeakerPercussion.EndEnvelope){v.Env=0;d.Amplitude=0;return;}
        double target=v.CachedHz;
        if(key is 35 or 36){
            // Actual executable key 35: 280 Hz (retro 200); key 36: 360 Hz.
            target=(float)(e*(key==35&&v.RetroHit?200:key==35?280:360)/(v.RetroHit?6.5:8));
            if(!v.RetroHit)d.Cutoff=target;
            d.SampleRate=Rate*target/d.BaseHz;
        }else if(Tom(key)){
            d.SampleRate=(float)(22050+e*44100.0/6);
            target=d.BaseHz*d.SampleRate/Rate;
            d.Cutoff=(float)(e/3f*11000);
        }
        v.CachedHz=target;
        d.Amplitude=SpeakerPercussion.AmplitudeEnvelope(key,e,key==39?SpeakerPercussion.NextVbRandom(ref vbSeed):1);
        v.Env=d.Amplitude;
        if(options.Filters&&v.UseFilter)DrumFilter(v,Math.Clamp(d.Cutoff,10,20000));
    }

    static double DrumSample(Voice v,EngineOptions options,ref uint vbSeed)
    {
        ref var d=ref v.Sound;
        int n=d.Position++;
        v.Age=d.Position/(double)Rate;
        int ms=(int)((long)n*1000/Rate);
        if(ms!=d.Millisecond){d.Millisecond=ms;DrumTick(v,options,ref vbSeed);}
        if(d.RawEnvelope<=SpeakerPercussion.EndEnvelope)return 0;
        // Noise/Sine/Square/Saw at native oscillator rate, resampled using
        // the recovered FMOD channel frequency.  Exact FMOD interpolation and
        // noise sequence are not exposed by the VB6 parameter routines.
        // Fetch sample zero once. Only elapsed output intervals advance
        // the source position, including when the source is slower than 44.1 kHz.
        int steps=(int)d.SampleClock;
        d.SampleClock-=steps;
        if(n==0)steps=1;
        d.SampleClock+=d.SampleRate/Rate;
        if(steps>0){
            if(v.Wave==5){
                for(int i=0;i<steps;i++){uint x=d.Seed;x^=x<<13;x^=x>>17;x^=x<<5;d.Seed=x;}
                v.Noise=d.Seed*(2.0/uint.MaxValue)-1;
            }else{
                v.Phase=(v.Phase+steps*d.BaseHz/Rate)%1;
                v.Noise=Shape(v.Wave,v.Phase);
            }
        }
        double sample=v.Noise;
        if(options.Glitches){if((n&3)==0)v.HeldSample=sample;sample=v.HeldSample;}
        if(options.Filters&&v.UseFilter){
            double filtered=v.B0*sample+v.Z1;
            v.Z1=v.B1*sample-v.A1*filtered+v.Z2;v.Z2=v.B2*sample-v.A2*filtered;
            sample=filtered;
            if(v.DrumKey==55){
                filtered=d.SecondaryB0*sample+d.SecondaryZ1;
                d.SecondaryZ1=d.SecondaryB1*sample-d.SecondaryA1*filtered+d.SecondaryZ2;
                d.SecondaryZ2=d.SecondaryB2*sample-d.SecondaryA2*filtered;
                sample=filtered;
            }
        }
        return sample*d.Amplitude*d.Strike;
    }
}
