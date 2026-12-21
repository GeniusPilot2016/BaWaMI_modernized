namespace Bawami.Engine;

// Rev134 info.txt, "Supported percussion". A PIT can only emit one
// square wave. Convert short filtered reference signals to timed periods
// ahead of playback, keeping the hardware thread free of DSP allocations.
internal static class SpeakerPercussion
{
    internal readonly record struct Pulse(double Hz,double Envelope,bool Gate=true);
    static readonly Lazy<Task<(Pulse[][] Normal,Pulse[][] Retro)>> banks=new(
        ()=>Task.Run(()=> (Build(false),Build(true))),LazyThreadSafetyMode.ExecutionAndPublication);
    internal static Task<(Pulse[][] Normal,Pulse[][] Retro)> PrepareAsync()=>banks.Value;
    internal static Pulse[] Track(int note,bool useRetro)
    {
        var prepared=PrepareAsync().GetAwaiter().GetResult();
        return (useRetro?prepared.Retro:prepared.Normal)[note];
    }

    static Pulse[][] Build(bool old)
    {
        var bank=new Pulse[128][];
        Array.Fill(bank,Array.Empty<Pulse>());
        foreach(int key in new[]{35,36,38,39,40,41,42,43,44,45,46,47,48,49,50,51,53,55,57,59,67,68,69,70,80,81,82}){
            int length=key switch{
                35 or 36=>56,41 or 43 or 45 or 47 or 48 or 50=>64,
                42=>13,44=>26,46=>74,49 or 57=>98,55=>80,51 or 59=>65,
                53=>52,80=>20,81=>76,69 or 82=>46,39=>32,_=>38};
            var track=bank[key]=new Pulse[length];
            int start=key switch{35=>360,36=>280,41=>250,43=>285,45=>330,47=>410,48=>500,50=>600,_=>0};
            bool reverse=key is 69 or 82;
            bool snare=key is 38 or 40;
            var noise=new Random(13400+key);
            double z1=0,z2=0,held=0,previous=0;
            int sample=0,lastEdge=-1;
            double period=0;
            for(int ms=0;ms<length;ms++){
                double t=ms/(length-1.0);
                double level=reverse?t:1-t;
                // Density approximates amplitude on the binary speaker.
                bool gate=ms==0&&!reverse||noise.NextDouble()<Math.Sqrt(level);
                if(start>0){
                    double hz=start*Math.Pow(.16,t);
                    // Approximate the normal kick's extra harmonics with short
                    // octave accents. Retro uses a plain square sweep.
                    if(!old&&(key is 35 or 36)&&ms%5==4&&ms<20)hz*=2;
                    track[ms]=new(hz,level);continue;
                }
                if(key is 67 or 68){
                    track[ms]=new(key==67?880:660,level,gate);continue;
                }
                double cutoff=key switch{
                    38=>250,40=>300,39=>1000,42 or 44 or 46=>8000,
                    51=>3300,59=>3500,53=>1800,55=>1350*Math.Pow(10500.0/1350,t),
                    69 or 70 or 82=>9500,_=>0};
                double q=key is 38 or 40 or 39 or 51 or 53 or 59 or 70 or 82?3.0:.707;
                double w=2*Math.PI*cutoff/Synth.Rate,c=Math.Cos(w),a=Math.Sin(w)/(2*q);
                double b0=(1-c)/(2*(1+a)),a1=-2*c/(1+a),a2=(1-a)/(1+a);
                int end=(ms+1)*Synth.Rate/1000;
                double sum=0;int edges=0;
                for(;sample<end;sample++){
                    if(key is 80 or 81){
                        if(sample%4==0)held=Math.Sin(2*Math.PI*2900*sample/Synth.Rate);
                    }else if(!old||!snare||sample%12==0)held=noise.NextDouble()*2-1;
                    double value=held;
                    if(cutoff>0){
                        value=b0*held+z1;
                        z1=2*b0*held-a1*value+z2;
                        z2=b0*held-a2*value;
                    }
                    if(previous<=0&&value>0){
                        if(lastEdge>=0){sum+=sample-lastEdge;edges++;}
                        lastEdge=sample;
                    }
                    previous=value;
                }
                if(edges>0)period=sum/edges;
                double tone=period>0?Synth.Rate/period:cutoff>0?cutoff:10000;
                if(key is 80 or 81)tone=ms==0?2900:Math.Clamp(tone,2750,3050);
                if(old&&snare&&ms%4!=0)tone=track[ms-1].Hz;
                track[ms]=new(Math.Clamp(tone,40,18000),level,gate);
            }
        }
        return bank;
    }
}
