namespace Bawami.Engine;

public sealed partial class Synth
{
    // Frequencies and sound families follow Rev134 info.txt and version info.txt.
    // Decay constants, Q, relative levels and sweep endpoints are reconstructed.
    // Strike levels compensate for the energy lost by each drum's own filter.
    // The shared percussion mix gain is applied after MIDI expression and filter.
    struct DrumSound
    {
        public int Position, Hold, Pan;
        public double StartHz, EndHz, Sweep, Decay, Level, Cutoff, Q, Rise;
        public double Left, Right, Pitch;
        public bool Reverse;
        public uint Seed;
    }

    static void StartDrum(Voice v,bool retro,int pan,uint seed,double stereo)
    {
        int key=v.DrumKey;
        ref var d=ref v.Sound;
        d.Pan=pan;
        double position=Math.Clamp(.5+(pan/127.0-.5)*stereo,0,1);
        d.Left=Math.Sqrt(1-position);
        d.Right=Math.Sqrt(position);
        d.Seed=seed|1u;
        d.Hold=1;
        d.Q=.707;
        d.Level=1;
        v.Wave=5;
        // Milliseconds for a 60 dB fall. Each hit has its own lifetime.
        double tail;
        switch(key){
            case 35:case 36:
                v.Wave=1;
                d.StartHz=key==35?360:280;
                d.EndHz=key==35?49:58;
                d.Sweep=key==35?17:13;
                d.Level=retro ? .80:1.05;
                d.Cutoff=retro?0:d.StartHz;
                tail=retro?225:key==35?390:320;
                break;
            case 41:case 43:case 45:case 47:case 48:case 50:
                v.Wave=0;
                d.StartHz=key switch{41=>250,43=>285,45=>330,47=>410,48=>500,_=>600};
                d.StartHz*=.92+.08*v.Velocity/127.0;
                d.EndHz=d.StartHz*.36;
                d.Sweep=33;
                d.Level=1.13;
                tail=510;
                break;
            case 38:case 40:
                d.Cutoff=key==38?250:300;
                d.Q=4.5;
                d.Hold=retro?12:1;
                d.Level=retro ? 1.30:4.20;
                tail=key==38?345:285;
                break;
            case 39:
                d.Cutoff=1000;d.Q=2.8;d.Level=2.20;tail=245;break;
            case 42:case 44:case 46:
                d.Cutoff=8000;
                d.Level=key==46 ? .85:1.15;
                tail=key==42?92:key==44?235:850;
                break;
            case 49:case 57:
                d.Level=.85;tail=key==49?1700:2100;break;
            case 55:
                d.Cutoff=1350;d.Level=1.35;tail=970;break;
            case 51:case 59:case 53:
                d.Cutoff=key==53?1800:key==51?3300:3500;
                d.Q=key==53?6:3.5;
                d.Level=key==53?1.05:.95;tail=key==53?690:1230;break;
            case 67:case 68:
                v.Wave=0;d.StartHz=key==67?880:660;d.Level=.80;tail=340;break;
            case 69:case 82:case 70:
                d.Cutoff=9500;d.Q=key==69 ? .707:key==82?1.6:2.3;
                d.Reverse=key!=70;d.Level=key==70?1.0:1.15;tail=key==70?123:90;break;
            case 80:case 81:
                v.Wave=0;d.StartHz=2900;d.Hold=4;d.Level=.85;
                tail=key==80?174:1320;break;
            default:throw new ArgumentOutOfRangeException(nameof(key));
        }
        d.Sweep=d.Sweep>0?Math.Exp(-1000/(Rate*d.Sweep)):1;
        d.Decay=Math.Exp(Math.Log(.001)*1000/(Rate*tail));
        d.Rise=1000/(Rate*tail);
        v.Env=d.Reverse?0:1;
        v.Boost=d.Level;
        v.CachedHz=d.StartHz;
        v.UseFilter=d.Cutoff>0;
        v.Attacking=false;
    }

    static void DrumFilter(Voice v,double hz)
    {
        v.CutoffHz=hz;
        double w=2*Math.PI*hz/Rate,c=Math.Cos(w),a=Math.Sin(w)/(2*v.Sound.Q);
        v.B0=v.B2=(1-c)/(2*(1+a));v.B1=2*v.B0;
        v.A1=-2*c/(1+a);v.A2=(1-a)/(1+a);
    }

    static double DrumSample(Voice v,EngineOptions options)
    {
        ref var d=ref v.Sound;
        int n=d.Position++;
        v.Age=d.Position/(double)Rate;
        if(d.Reverse){
            double t=n*d.Rise;
            v.Env=t>=1?0:Math.Min(1,t*1.12)*Math.Min(1,(1-t)*12);
        }else v.Env*=d.Decay;

        if(v.Wave==5){
            v.NoisePhase+=Math.Min(1,d.Pitch/d.Hold);
            if(n==0||v.NoisePhase>=1){
                if(v.NoisePhase>=1)v.NoisePhase-=1;
                uint x=d.Seed;
                x^=x<<13;x^=x>>17;x^=x<<5;d.Seed=x;
                v.Noise=x*(2.0/uint.MaxValue)-1;
            }
        }else{
            v.Phase=Advance(v.Phase,v.CachedHz);
            if(n%d.Hold==0)v.Noise=Shape(v.Wave,v.Phase);
            if(d.EndHz>0)v.CachedHz=d.EndHz+(v.CachedHz-d.EndHz)*d.Sweep;
        }
        double sample=v.Noise;
        if(options.Glitches){
            if((n&3)==0)v.HeldSample=sample;
            sample=v.HeldSample;
        }
        if(options.Filters&&v.UseFilter){
            if(n==0||((n&31)==0&&(v.DrumKey is 35 or 36 or 55))){
                double hz=v.DrumKey switch{
                    35 or 36=>v.CachedHz,
                    55=>1350*Math.Pow(10500.0/1350,Math.Min(1,v.Age/.16)),
                    _=>d.Cutoff};
                DrumFilter(v,Math.Clamp(hz*d.Pitch,20,20000));
            }
            double filtered=v.B0*sample+v.Z1;
            v.Z1=v.B1*sample-v.A1*filtered+v.Z2;
            v.Z2=v.B2*sample-v.A2*filtered;
            sample=filtered;
        }
        double onset=Math.Min(1,(n+1)/24.0);
        return sample*onset*v.Env*(v.Velocity/127.0)*(options.Filters||!v.UseFilter?d.Level:Math.Min(1,d.Level));
    }
}
