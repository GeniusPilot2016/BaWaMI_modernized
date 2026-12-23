namespace Bawami.Engine;

/// <summary>Pitch and interval representation documented by revision 134.</summary>
public static class PitMath
{
    public const double ClockHz=1193180;
    public const int SilenceDivisor=29; // 1d00 in the original /pitdump format.
    public static double LowestNoteHz(int note)=>880*Math.Pow(2,(note-69)/12.0);
    public static double CanonicalMinimum(double hz)
    {
        if(!double.IsFinite(hz)||hz<=0)return LowestNoteHz(36);
        return LowestNoteHz((int)Math.Clamp(Math.Round(69+12*Math.Log2(hz/880)),12,95));
    }
    // If a note is below the chosen minimum, try the same note one or more octaves up.
    public static double Fold(double hz,double minimum)
    {
        if(!double.IsFinite(hz)||hz<=0)return 0;
        if(!double.IsFinite(minimum)||minimum<=0)return hz;
        // Avoid spurious octave changes at a note's exact floating-point boundary.
        while(hz<minimum*(1-1e-12))hz*=2;
        return hz;
    }
    public static int Divisor(double hz)=>!double.IsFinite(hz)||hz<=0?0:
        (int)Math.Clamp(Math.Round(ClockHz/hz),2,65535);
}
