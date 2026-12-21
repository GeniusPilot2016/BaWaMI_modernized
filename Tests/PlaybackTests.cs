using Bawami;
using Bawami.Engine;
using System.Diagnostics;

static void Expect(bool condition,string name){if(!condition)throw new Exception(name);}
var defaults=new AppSettings();
Expect(defaults.Gain==.88&&defaults.Loop&&defaults.Engine.Detune==.04&&defaults.Engine.Polyphony==24&&
       defaults.Engine.Stereo==1&&!defaults.Engine.Mix8Bit&&!defaults.Engine.Glitches&&!defaults.Engine.RetroPercussion&&
       defaults.Engine.Filters&&defaults.Engine.Effects&&defaults.Fps==30,"Rev134 factory defaults");
var synth=new Synth{Loop=false,Options=new EngineOptions{Effects=false}};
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

var unit=new Synth{Options=new EngineOptions{Detune=0,MultiOsc=false,ModDepth=0}};
unit.LiveSystem([0xf0,0x43,0x10,0x4c,8,0,0x0e,0,0xf7]);
Expect(unit.Snapshot(false)[0].RandomPan,"XG random pan");
unit.Live(0xb0,10,0);
Expect(!unit.Snapshot(false)[0].RandomPan&&unit.Snapshot(false)[0].Pan==0,"CC10 zero is hard left");
unit.LiveSystem([0x41,16,0x42,0x12,0x40,0x11,0x19,75,0]);
Expect(unit.Snapshot(false)[0].Volume==75,"GS part 1 volume");
unit.LiveSystem([0x41,16,0x42,0x12,0x40,0x21,16,62,0]);
Expect(unit.Snapshot(false)[0].Sensitivity==-2,"Inverted GS bend sensitivity");
unit.Live(0x90,69,100);
double PlaybackRate()=>unit.VoiceSnapshot()[0].SampleRate;
double baseline=PlaybackRate();
unit.LiveSystem([0x7f,127,4,4,0,76]);
Expect(Math.Abs(PlaybackRate()-2*baseline)<=1,"Master octave");
unit.LiveSystem([0x7e,127,8,2,0,1,69,57,0,0]);
Expect(Math.Abs(PlaybackRate()-baseline)<=1,"Single note plus master");
unit.LiveSystem([0x7e,127,8,2,0,1,69,127,127,127]);
Expect(Math.Abs(PlaybackRate()-baseline)<=1,"No-change tuning sentinel");
unit.LiveSystem([0x7e,127,9,1]);
Expect(unit.ActiveCount==0&&unit.Snapshot(false)[0].Volume==127,"Reset");
var cli=Rev134Arguments.Parse(["/nosave","/playnow","2","/seek","50%","/oci","2","028_008_001","/multimute","49ef"],new AppSettings());
cli.Apply(unit);
Expect(unit.Overrides()[1].Msb==8&&unit.Snapshot(false).Count(c=>c.Muted)==4,"Bank and mute mask");
Expect(cli.StartTime(new MidiSong("seek",[new(0,0xc0,1,0),new(1,0x90,60,0),new(2,0x90,60,100)],3))==2,"Skip zero-velocity note");
var other=new Synth();
Rev134Arguments.Parse(Rev134Arguments.Copy(unit).Split(' '),new AppSettings(),true).Apply(other);
Expect(Rev134Arguments.Copy(unit)==Rev134Arguments.Copy(other),"Clipboard round trip");
var lcd=new CanvasLcd();
lcd.Handle([0x41,16,0x45,0x12,16,0,0,..System.Text.Encoding.ASCII.GetBytes("Behind Closed Doors"),0],10);
Expect(lcd.View(10.3).Item1=="ehind Closed Doo","LCD first scroll");
var dots=new byte[64];dots[0]=16;dots[63]=16;
lcd.Handle([0x41,16,0x45,0x12,16,1,0,..dots,0],10);
Expect(lcd.View(11).Item2 is { } bits&&bits[0,0]&&bits[15,15]&&!bits[1,0],"LCD corners");
Expect(lcd.View(13).Item2==null&&lcd.View(13).Item1.Length==16,"Independent LCD expiry");
Console.WriteLine("Rev134 parameter, tuning and display checks passed.");

// Speaker percussion tables are prepared asynchronously so hardware-output
// startup never builds their reference waveforms on the UI thread.
var speakerPreparation=SpeakerPercussion.PrepareAsync();
speakerPreparation.GetAwaiter().GetResult();
Expect(SpeakerPercussion.Track(35,false).Length>0&&SpeakerPercussion.Track(35,true).Length>0,"Both speaker percussion banks prepared");

// Sound-card percussion must remain audible at the standard master gain,
// including the narrow resonant snare filters and fast-decaying hats.
static float[] DrumRender(int note,int velocity=100,int volume=127,int expression=127,
    int pan=64,bool retro=false,bool filters=true,bool mix8=false)
{
    var drums=new Synth{Gain=.88,Options=new EngineOptions{
        Effects=false,RetroPercussion=retro,Filters=filters,Mix8Bit=mix8
    }};
    drums.Live(0xb9,7,volume);
    drums.Live(0xb9,11,expression);
    drums.Live(0xb9,10,pan);
    drums.Live(0x99,note,velocity);
    var samples=new float[Synth.Rate/5]; // 100 ms of stereo output.
    drums.Read(samples,0,samples.Length);
    return samples;
}
static double Rms(float[] samples)=>Math.Sqrt(samples.Average(x=>(double)x*x));
static double Peak(float[] samples)=>samples.Max(x=>Math.Abs(x));
foreach(bool retro in new[]{false,true})
foreach(bool filters in new[]{false,true})
foreach(int key in new[]{35,36,38,39,40,41,42,43,44,45,46,47,48,49,50,51,53,55,57,59,67,68,69,70,80,81,82}){
    var samples=DrumRender(key,retro:retro,filters:filters);
    Expect(samples.All(float.IsFinite),$"Finite percussion {key}");
    Expect(Peak(samples)>.065&&Rms(samples)>.012,$"Audible percussion {key}, retro={retro}, filters={filters}");
}
var fullHit=DrumRender(38);
Expect(DrumRender(35,filters:true).SequenceEqual(DrumRender(35,filters:false)),"Kick sweep is not filtered");
Expect(Rms(DrumRender(38,velocity:50))<Rms(fullHit)*.6,"Drum velocity");
Expect(Rms(DrumRender(38,volume:64))<Rms(fullHit)*.6,"Drum channel volume");
Expect(Rms(DrumRender(38,expression:64))<Rms(fullHit)*.6,"Drum channel expression");
Expect(Peak(DrumRender(38,volume:0))==0,"Drum volume zero");
Expect(Peak(DrumRender(38,expression:0))==0,"Drum expression zero");
var leftHit=DrumRender(38,pan:0);
Expect(leftHit.Where((_,i)=>i%2==1).All(x=>x==0),"Drum hard-left pan");
Expect(Peak(DrumRender(42,mix8:true))>.065,"Audible 8-bit hi-hat");
Console.WriteLine("Sound-card percussion levels checked.");

// Channel 10 defaults to percussion, but manual and explicit part-mode
// changes are supported. Bank/program initialization alone leaves drums on.
var selectableDrums=new Synth{Options=new EngineOptions{Effects=false}};
Expect(selectableDrums.Snapshot(false)[9].Drum,"Channel 10 starts as percussion");
selectableDrums.Live(0xb9,0,0);
selectableDrums.Live(0xb9,32,0);
selectableDrums.Live(0xc9,0,0);
Expect(selectableDrums.Snapshot(false)[9].Drum,"Ordinary bank/program setup preserves default percussion");
selectableDrums.SetOverride(9,new ChannelOverride(Program:1,Drum:false,Volume:100));
Expect(!selectableDrums.Snapshot(false)[9].Drum&&selectableDrums.Snapshot(false)[9].Volume==100,"Channel 10 can become melodic");
selectableDrums.Live(0x99,60,100);
Expect(selectableDrums.VoiceUsage().Held>0&&selectableDrums.VoiceUsage().Percussion==0,"Channel 10 allocates tone in melodic mode");
selectableDrums.SetOverride(9,new ChannelOverride(Drum:true));
Expect(selectableDrums.ActiveCount==0,"Mode change clears previous tone voices");
selectableDrums.Live(0x99,36,100);
Expect(selectableDrums.VoiceUsage().Percussion>0,"Channel 10 allocates drums after switching back");
var chokeDrums=new Synth{Options=new EngineOptions{Effects=false}};
chokeDrums.Live(0x99,38,100);chokeDrums.Live(0x99,40,100);
Expect(chokeDrums.ActiveCount==1,"Snare variants share a choke group");
chokeDrums.Live(0x99,49,100);chokeDrums.Live(0x99,57,100);
Expect(chokeDrums.ActiveCount==2,"Crash variants share a choke group");
var drumBuffer=new float[2048];
selectableDrums.Read(drumBuffer,0,drumBuffer.Length);
Expect(Peak(drumBuffer)>.065,"Channel 10 sound-card output");
selectableDrums.Stop();
selectableDrums.ClearOverrides();
selectableDrums.Live(0x99,36,100);
var speakerHit=selectableDrums.SpeakerStep(44,130.8,.1);
Expect(speakerHit.Frequency>0&&speakerHit.Count==-1,"Channel 10 PC speaker percussion");
selectableDrums.LiveSystem([0x41,16,0x42,0x12,0x40,0x10,0x15,0,0]);
Expect(!selectableDrums.Snapshot(false)[9].Drum,"Explicit GS tone mode");
selectableDrums.LiveSystem([0x43,16,0x4c,8,9,7,1]);
Expect(selectableDrums.Snapshot(false)[9].Drum,"Explicit XG drum mode");
selectableDrums.LiveSystem([0x43,16,0x4c,8,9,7,0]);
Expect(!selectableDrums.Snapshot(false)[9].Drum,"Explicit XG tone mode");
selectableDrums.LiveSystem([0x7e,127,9,1]);
Expect(selectableDrums.Snapshot(false)[9].Drum,"Reset restores channel 10 default");
selectableDrums.SetOverride(0,new ChannelOverride(Drum:true));
Expect(selectableDrums.Snapshot(false)[0].Drum,"Other channels can enable percussion");
selectableDrums.SetOverride(0,new ChannelOverride(Drum:false));
Expect(!selectableDrums.Snapshot(false)[0].Drum&&selectableDrums.Snapshot(false)[9].Drum,"Channel modes remain independent");
Console.WriteLine("Selectable channel 10 percussion checked.");
