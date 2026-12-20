using Bawami;
using Bawami.Engine;
using System.Diagnostics;

static void Expect(bool condition,string name){if(!condition)throw new Exception(name);}
var defaults=new AppSettings();
Expect(defaults.Gain==.88&&defaults.Loop&&defaults.Engine.Detune==.04&&defaults.Engine.Polyphony==24&&
       defaults.Engine.Stereo==1&&!defaults.Engine.Mix8Bit&&!defaults.Engine.Glitches&&!defaults.Engine.RetroPercussion&&
       defaults.Engine.Filters&&defaults.Engine.Effects&&defaults.Fps==30,"Rev134 factory defaults");
var synth=new Synth{Loop=false};
var events=new List<MidiMessage>();
for(int i=0;i<16;i++)events.Add(new(0,0xb0+i,64,127));
for(int i=0;i<3200;i++)events.Add(new(0,0x90+(i%16),36+(i%60),100));
for(int i=0;i<3200;i++)events.Add(new(.1,0x80+(i%16),36+(i%60),0));
for(int i=0;i<16;i++)events.Add(new(.2,0xb0+i,121,0));
for(int i=0;i<16;i++)events.Add(new(.3,0xb0+i,120,0));
var song=new MidiSong("Dense event burst",events,.3);
int seen=0;synth.MessagePlayed+=_=>seen++;
synth.Load(song);synth.Play();
var buffer=new float[8192];
var clock=Stopwatch.StartNew();
bool producedAudio=false;
for(int i=0;i<12;i++){
    Expect(synth.Read(buffer,0,buffer.Length)==buffer.Length,"Complete callback");
    Expect(buffer.All(float.IsFinite),"Finite audio");
    producedAudio|=buffer.Any(v=>Math.Abs(v)>.0001);
}
Expect(producedAudio,"Audio produced");
Expect(seen==events.Count,"All dense events delivered");
Expect(!synth.Playing&&synth.ActiveCount==0,"No stuck voices at end");
Expect(buffer.All(v=>Math.Abs(v)<.0001),"Silent after all-sound-off");
Console.WriteLine($"Rendered {12*4096/(double)Synth.Rate:F3}s dense MIDI in {clock.Elapsed.TotalMilliseconds:F1}ms (offline)");
synth.Live(0x90,69,100);synth.Live(0xb0,64,127);synth.Live(0x80,69,0);synth.Live(0xb0,121,0);
synth.Panic();synth.Read(buffer,0,buffer.Length);
Expect(synth.ActiveCount==0&&buffer.All(v=>v==0),"Panic silence");
using var release=new ManualResetEventSlim(false);
using var entered=new ManualResetEventSlim(false);
using var delivered=new ManualResetEventSlim(false);
using(var queue=new MidiOutputQueue((m,_)=>{
    if(m.HasValue){entered.Set();release.Wait(2000);}else delivered.Set();
})){
    queue.Submit(new(0,0x90,60,100));Expect(entered.Wait(2000),"Worker started");
    Task enqueue=Task.Run(()=>{for(int i=0;i<9000;i++)queue.Submit(new(0,0x80,60,0));queue.Panic();});
    bool nonBlocking=enqueue.Wait(1000);release.Set();Expect(nonBlocking,"Slow external MIDI does not block producer");
    Expect(delivered.Wait(2000),"Queue sends panic");
}
Console.WriteLine("Playback regression checks passed.");
Expect(Math.Abs(PitMath.LowestNoteHz(36)-130.81278265)<.000001,"Exact minimum note frequency");
Expect(PitMath.CanonicalMinimum(131)==PitMath.LowestNoteHz(36),"Migrate rounded speaker minimum");
Expect(PitMath.Fold(PitMath.LowestNoteHz(36),PitMath.LowestNoteHz(36))==PitMath.LowestNoteHz(36),"No spurious octave fold at cutoff");
Expect(PitMath.Divisor(440)==2712&&PitMath.Divisor(0)==0,"Rev134 PIT clock/divisor");
Console.WriteLine("PIT pitch boundary checks passed.");
