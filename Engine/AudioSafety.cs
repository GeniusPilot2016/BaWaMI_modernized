namespace Bawami.Engine;

public sealed record SafetyOptions
{
    public bool LimitPeaks {get;init;}=true;
    public bool BlockDc {get;init;}=true;
    public bool SmoothAttack {get;init;}=true;
    public bool AdaptiveDisplay {get;init;}=true;
    public bool StrictMidi {get;init;}=true;
    public bool FilterText {get;init;}
    public bool HideLyrics {get;init;}
    public bool HideGraphics {get;init;}
    public bool Workplace {get;init;}
}

internal sealed class AudioSafety
{
    // 114/128 is just below -1 dBFS and exactly representable in 8-bit mode.
    internal const float Ceiling=114f/128;
    static readonly double pole=Math.Exp(-2*Math.PI*10/Synth.Rate);
    static readonly double release=Math.Exp(-1.0/(.05*Synth.Rate));
    double prevL,prevR,dcL,dcR,level=1;
    public void Reset(){prevL=prevR=dcL=dcR=0;level=1;}

    // If the maths has gone horribly wrong, output silence and start the filters afresh.
    public void Process(ref float left,ref float right,SafetyOptions settings)
    {
        if(!float.IsFinite(left)||!float.IsFinite(right)){
            Reset();left=right=0;return;
        }
        double l=left,r=right;
        dcL=l-prevL+pole*dcL;dcR=r-prevR+pole*dcR;
        prevL=l;prevR=r;
        if(settings.BlockDc){l=dcL;r=dcR;}
        // Turn down both sides together, or a loud sound on the left could shift the stereo image.
        if(settings.LimitPeaks){
            double peak=Math.Max(Math.Abs(l),Math.Abs(r));
            level=Math.Min(1-(1-level)*release,peak>Ceiling?Ceiling/peak:1);
            l*=level;r*=level;
        }else level=1;
        left=(float)Math.Clamp(l,-1,1);right=(float)Math.Clamp(r,-1,1);
    }
}
