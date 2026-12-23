using System.Diagnostics;
using System.IO;
namespace Bawami.Engine;

// Opt-in runtime trace, compatible with the original /pitdump 4 600 1d00
// representation. No I/O on the hardware thread until recording ends.
// The elapsed clock starts on hardware output initialization; trim idle prefixes
// separately before comparing with a reference run.
public sealed class PitDumpRecorder : IDisposable
{
    readonly int interval,silence;
    readonly string path;
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly byte[] data;
    int pairs;
    public PitDumpRecorder(string path,int interval=4,int seconds=600,int silence=PitMath.SilenceDivisor){
        this.path=path;
        this.interval=interval;
        this.silence=silence;
        long capacity=(seconds*1000L+interval-1)/interval;
        data=new byte[checked((int)(2*capacity))];
        watch.Restart();
    }
    public static PitDumpRecorder? FromEnvironment()
    {
        string? path=Environment.GetEnvironmentVariable("BAWAMI_PIT_DUMP");
        return string.IsNullOrWhiteSpace(path)?null:new PitDumpRecorder(Path.GetFullPath(path));
    }
    // Record the divisor, i.e. the thing the timer works with, rather than an approximation of the resulting pitch.
    public void Sample(int divisor)
    {
        int target=(int)Math.Min(data.Length/2,watch.ElapsedMilliseconds/interval+1);
        int d=divisor==0?silence:divisor;
        while(pairs<target){
            data[pairs*2]=(byte)d;data[pairs*2+1]=(byte)(d>>8);pairs++;
        }
    }
    public void Dispose()
    {
        using var file=File.Create(path);
        file.Write(data,0,pairs*2);
    }
}
