using NAudio.Wave;
using System.Diagnostics;
using System.IO;
namespace Bawami.Engine;
public sealed class Output : IDisposable
{
    readonly RealtimeLoadMeter audioLoad=new();
    static double NowMs()=>Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency;
    public bool SoundThreadOverloaded=>audioLoad.WarningVisible(NowMs());
    public void ResetLoadMeter()=>audioLoad.Reset();

    // NAudio calls Read from its real-time output thread. A request for N
    // interleaved samples has exactly N/(sampleRate*channels) seconds of budget.
    sealed class MeasuredSource(Synth source, RealtimeLoadMeter meter):ISampleProvider
    {
        public WaveFormat WaveFormat=>source.WaveFormat;
        public int Read(float[] buffer,int offset,int count)
        {
            double start=NowMs();
            bool active=source.HasPlaybackActivity;
            int n=source.Read(buffer,offset,count);
            active|=source.HasPlaybackActivity;
            double end=NowMs();
            meter.Observe(active,end-start,n*1000.0/(WaveFormat.SampleRate*WaveFormat.Channels),end);
            return n;
        }
    }
    WaveOutEvent? wave;
    CancellationTokenSource? cancel;
    Thread? thread;
    public void SoundCard(Synth synth,int device,int latency=93,int buffers=3,Action<Exception>? failed=null)
    {
        Stop();buffers=Math.Clamp(buffers,2,8);
        // DesiredLatency is the total across NAudio buffers, not one buffer.
        var w=new WaveOutEvent{DeviceNumber=device,DesiredLatency=Math.Clamp(latency,12,372)*buffers,NumberOfBuffers=buffers};
        w.PlaybackStopped+=(_,e)=>{if(e.Exception!=null)failed?.Invoke(e.Exception);};
        try{w.Init(new MeasuredSource(synth,audioLoad),true);w.Play();wave=w;}catch{w.Dispose();throw;}
    }
    public void Hardware(Synth synth,int sliceMs,double min,double cutoff,Action<Exception> failed,int cycleMs=0,int minCycles=1)
    {
        Stop();var c=new CancellationTokenSource();cancel=c;
        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        thread=new Thread(()=>{
            try{
                using var speaker=new PcSpeaker();using var trace=PitDumpRecorder.FromEnvironment();started.TrySetResult(true);
                var clock=Stopwatch.StartNew();long last=clock.ElapsedTicks;double remainder=0;
                long next=last;
                while(!c.IsCancellationRequested){
                    long now=clock.ElapsedTicks;
                    trace?.Sample(speaker.CurrentDivisor);
                    if(now<next){if((next-now)*1000/Stopwatch.Frequency>2)Thread.Sleep(1);else Thread.SpinWait(80);continue;}
                    var exact=(now-last)*Synth.Rate/(double)Stopwatch.Frequency+remainder;
                    var frames=(int)Math.Min(exact,Synth.Rate/4);remainder=exact-Math.Floor(exact);last=now;
                    var (hz,count)=synth.SpeakerStep(frames,min,cutoff);speaker.Tone(hz);
                    double actual=cycleMs>0&&count>1?Math.Max(sliceMs,cycleMs/(double)count):sliceMs;if(hz>0)actual=Math.Max(actual,minCycles*1000.0/hz);next=now+(long)(actual/1000.0*Stopwatch.Frequency);
                }
            }catch(Exception e){if(!started.TrySetException(e))failed(e);}
        }){IsBackground=true,Name="Physical PC speaker",Priority=ThreadPriority.AboveNormal};
        thread.Start();
        try{started.Task.GetAwaiter().GetResult();}catch{Stop();throw;}
    }
    public void Stop()
    {
        if(wave!=null){wave.Stop();wave.Dispose();wave=null;}
        if(cancel!=null){cancel.Cancel();thread?.Join();cancel.Dispose();cancel=null;thread=null;}
        audioLoad.Reset();
    }
    public void Dispose()=>Stop();
}
