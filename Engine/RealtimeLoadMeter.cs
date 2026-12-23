namespace Bawami.Engine;

/// <summary>
/// Sound-thread deadline monitor. Observations use a monotonic clock,
/// not the WPF dispatcher, system clock, or whole-machine CPU percentage.
/// </summary>
public sealed class RealtimeLoadMeter
{
    public const int ConsecutiveOverrunsRequired = 3;
    public const double HoldMilliseconds = 10000;
    readonly object gate = new();
    int consecutiveOverruns;
    double warningUntil;
    // A single late buffer may be a fluke. Three consecutive ones are worth showing the warning for.
    public void Observe(bool active, double renderMilliseconds, double bufferMilliseconds, double nowMilliseconds)
    {
        lock(gate)
        {
            if(!active)
            {
                consecutiveOverruns=0;
                warningUntil=0;
                return;
            }
            if(!double.IsFinite(renderMilliseconds)||!double.IsFinite(bufferMilliseconds)||bufferMilliseconds<=0)
                return;
            if(renderMilliseconds>=bufferMilliseconds)
            {
                if(consecutiveOverruns<ConsecutiveOverrunsRequired)consecutiveOverruns++;
                if(consecutiveOverruns>=ConsecutiveOverrunsRequired)warningUntil=nowMilliseconds+HoldMilliseconds;
            }
            else consecutiveOverruns=0;
        }
    }
    public bool WarningVisible(double nowMilliseconds)
    {
        lock(gate)return warningUntil>nowMilliseconds;
    }
    public void Reset()
    {
        lock(gate){consecutiveOverruns=0;warningUntil=0;}
    }
}
