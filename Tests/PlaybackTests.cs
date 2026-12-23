using Bawami;
using Bawami.Engine;
using System.Diagnostics;

static void Expect(bool condition,string name){if(!condition)throw new Exception(name);}
var defaults=new AppSettings();
Expect(defaults.Gain==.88&&defaults.Loop&&defaults.Engine.Detune==.04&&defaults.Engine.Polyphony==24&&
       defaults.Engine.Stereo==1&&!defaults.Engine.Mix8Bit&&!defaults.Engine.Glitches&&!defaults.Engine.RetroPercussion&&
       defaults.Engine.Filters&&defaults.Engine.Effects&&defaults.Fps==30,"Rev134 factory defaults");
var synth=new Synth{Loop=false,Options=new EngineOptions{Effects=false}};
// Give the synth a thoroughly unreasonable number of notes and see if any get left behind.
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

// A single documented native roster drives the sound-card and speaker.
Expect(SpeakerPercussion.Supported(35)&&SpeakerPercussion.IsNoise(38)
       &&!SpeakerPercussion.Supported(127),"Native drum roster");

// Rev134 executable-derived exact single-precision envelope values.
Expect(SpeakerPercussion.InitialEnvelope(35,false,1)==8f,"Normal kick accumulator");
Expect(SpeakerPercussion.InitialEnvelope(35,true,1)==6.5f,"Retro kick accumulator");
Expect(SpeakerPercussion.AdvanceEnvelope(35,false,8f)==8f*.9824f,"Kick 35 step");
Expect(SpeakerPercussion.AdvanceEnvelope(36,false,8f)==8f*.9735f,"Kick 36 step");
Expect(SpeakerPercussion.AdvanceEnvelope(42,false,2.7f)==2.7f-.0765f,"Closed hi-hat linear step");
Expect(SpeakerPercussion.AdvanceEnvelope(49,false,2.7f)==2.7f*.9972f,"Crash decay");
Expect(!SpeakerPercussion.SpeakerSupported(46)&&!SpeakerPercussion.SpeakerSupported(51)
       &&!SpeakerPercussion.SpeakerSupported(53)&&!SpeakerPercussion.SpeakerSupported(59),"Original speaker cymbal exclusions");
Expect(SpeakerPercussion.NoiseRate(38,44100)==3200&&SpeakerPercussion.NoiseRate(40,44100)==3900
       &&SpeakerPercussion.NoiseRate(42,44100)==6150,"Recovered speaker gate rates");
Expect(SpeakerPercussion.GateProbability(8)==.5,"Original gate probability cap");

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
    Expect(Peak(samples)>0&&Rms(samples)>0,$"Audible percussion {key}, retro={retro}, filters={filters}");
}
// First-difference energy increases when the hat's low frequencies are removed.
static double Brightness(float[] samples)
{
    double delta=0,power=0;
    for(int i=2;i<samples.Length;i+=2){
        double d=samples[i]-samples[i-2];
        delta+=d*d;
        power+=(double)samples[i]*samples[i];
    }
    return delta/power;
}
foreach(int key in new[]{42,44,46,69,70,82})
    Expect(Brightness(DrumRender(key))>Brightness(DrumRender(key,filters:false)),
           $"High-pass direction for {key}");
foreach(int key in new[]{49,57})
    Expect(DrumRender(key).SequenceEqual(DrumRender(key,filters:false)),$"Unfiltered crash {key}");
static double HitRate(int key,int wheel=64)
{
    var test=new Synth{Options=new EngineOptions{Effects=false}};
    test.Live(0xe9,0,wheel);
    test.Live(0x99,key,100);
    test.Live(0xe9,0,64); // A later wheel event must not retune this hit.
    test.Read(new float[2],0,2);
    return test.VoiceSnapshot().Single().SampleRate;
}
foreach(int key in new[]{42,44,46,49,55,57}){
    double expected=44100.0/245*440*Math.Pow(2,(key-69)/12.0);
    Expect(Math.Abs(HitRate(key)-expected)<=1,$"Keyed playback rate {key}");
    Expect(Math.Abs(HitRate(key,96)-expected*Math.Pow(2,1/12.0))<=1,$"Onset bend {key}");
}
foreach(int key in new[]{51,53,59})
    Expect(HitRate(key,96)==22500,$"Fixed ride rate {key}");
double halfLevel=Rms(DrumRender(49,velocity:64))/Rms(DrumRender(49,velocity:127));
Expect(halfLevel>.41&&halfLevel<.44,"Rev134 nonlinear drum gain");
var fullHit=DrumRender(38);
Expect(!DrumRender(35,filters:true).SequenceEqual(DrumRender(35,filters:false)),"Normal kick is filtered square");
Expect(DrumRender(35,retro:true,filters:true).SequenceEqual(DrumRender(35,retro:true,filters:false)),"Retro kick is unfiltered square");
Expect(Rms(DrumRender(38,velocity:50))<Rms(fullHit)*.6,"Drum velocity");
Expect(Rms(DrumRender(38,volume:64))<Rms(fullHit)*.6,"Drum channel volume");
Expect(Rms(DrumRender(38,expression:64))<Rms(fullHit)*.6,"Drum channel expression");
Expect(Peak(DrumRender(38,volume:0))==0,"Drum volume zero");
Expect(Peak(DrumRender(38,expression:0))==0,"Drum expression zero");
var leftHit=DrumRender(38,pan:0);
Expect(leftHit.Where((_,i)=>i%2==1).All(x=>x==0),"Drum hard-left pan");
Expect(Peak(DrumRender(42,mix8:true))>0,"Audible 8-bit hi-hat");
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
Expect(chokeDrums.ActiveCount==2,"Lower and upper snare are individual choke groups");
chokeDrums.Live(0x99,49,100);chokeDrums.Live(0x99,57,100);
Expect(chokeDrums.ActiveCount==4,"Crash cymbals are individual choke groups");
chokeDrums.Live(0x99,46,100);chokeDrums.Live(0x99,42,100);
Expect(chokeDrums.ActiveCount==5,"Closed hat stops an open hat");
chokeDrums.Live(0x99,42,0);
Expect(chokeDrums.ActiveCount==4,"Zero-velocity note-on stops a marked hit");
chokeDrums.Live(0x89,38,0);
Expect(chokeDrums.ActiveCount==4,"Ordinary note-off does not stop percussion");
chokeDrums.SetOverride(0,new ChannelOverride(Drum:true));
chokeDrums.Live(0x90,38,100);
Expect(chokeDrums.ActiveCount==5,"Percussion choke is local to its MIDI channel");
var repeatedHits=new Synth();
foreach(int key in new[]{51,53,59}){
    repeatedHits.Live(0x99,key,100);
    repeatedHits.Live(0x99,key,100);
}
Expect(repeatedHits.ActiveCount==3,"Rides and bell replace only their own previous hit");
repeatedHits.Live(0x99,42,100);
repeatedHits.Live(0x99,46,100);
Expect(repeatedHits.ActiveCount==5,"Short closed hat finishes underneath an open hat");
Expect(SpeakerPercussion.PercussionDivisor(8)==1193182/19&&
       SpeakerPercussion.PercussionDivisor(50000)==1193182/32000&&
       SpeakerPercussion.PercussionDivisor(200.6)==1193182/201,"PIT frequency limits and rounding");
foreach(int key in new[]{37,54,83,85}){
    var mapped=new Synth();
    mapped.Live(0x99,key,100);
    Expect(mapped.SpeakerStep(1,130.8,0).Count==SpeakerPercussion.DirectNoise,$"No pitched beep for noise preset {key}");
    Expect(Peak(DrumRender(key))>0,$"NAudio still plays noise preset {key}");
}
// Independent expectations for every key in the shipped percussion map.
var sweep=new Synth{Options=new EngineOptions{Effects=false}};
for(int key=0;key<128;key++){
    sweep.Stop();
    sweep.Live(0x99,key,100);
    var onset=sweep.SpeakerStep(5,130.8,.65);
    int expectedRoute=key switch{
        22 or 23=>1, // MC-500 Beep 1 and 2 are intentional.
        0 or 1 or 2 or 3 or 4 or 5 or 8 or 9 or 12 or 13 or 33 or
        35 or 36 or 41 or 43 or 45 or 47 or 48 or 50=>SpeakerPercussion.PitchedDrum,
        28 or 37 or 38 or 39 or 40 or 42 or 44 or 49 or 54 or 55 or 57 or
        67 or 68 or 69 or 70 or 75 or 76 or 77 or 80 or 81 or 82 or 83 or
        85 or 97 or 98 or 99 or 100 or 111 or 115 or 116 or 117=>SpeakerPercussion.DirectNoise,
        _=>0
    };
    Expect(onset.Count==expectedRoute,$"Speaker routing for key {key}");
    if(expectedRoute==SpeakerPercussion.PitchedDrum)
        Expect(onset.Frequency>0&&onset.Frequency<=700,$"Kick/tom pitch for {key}");
}
foreach(int key in new[]{37,54,67,68,75,76,77,80,81,83,85}){
    sweep.Stop();
    sweep.Live(0x90,60,100);
    sweep.Live(0x99,key,100);
    bool up=false,down=false,resumed=false;
    for(int step=0;step<2000;step++){
        var hit=sweep.SpeakerStep(5,130.8,0);
        if(hit.Count==1){resumed=true;break;}
        Expect(hit.Count==SpeakerPercussion.DirectNoise&&hit.Frequency is 0 or 1,
               $"Only direct speaker pulses during strike {key}");
        up|=hit.Frequency==1;down|=hit.Frequency==0;
    }
    Expect(up&&down&&resumed,$"Strike {key} changes state and gives the melody back");
}
sweep.Stop();
sweep.Live(0x99,76,100);
sweep.SpeakerStep(90,130.8,0);
int firstStrikeSlot=sweep.SpeakerSlot;
sweep.Live(0x99,76,100);
sweep.SpeakerStep(5,130.8,0);
Expect(sweep.SpeakerSlot>=0&&sweep.SpeakerSlot!=firstStrikeSlot,"Repeated woodblock starts a fresh strike");
sweep.Stop();
sweep.SetOverride(9,new ChannelOverride(Drum:false));
sweep.Live(0x99,81,100);
Expect(sweep.SpeakerStep(44,130.8,0).Count==1,"Melodic channel 10 retains pitched notes");
Expect(SpeakerPercussion.SpeakerKey(-1,75,new InstrumentChoice(1,0,0,"Custom"))==-1,
       "Custom tone mappings stay pitched");
var reused=new Synth{Options=new EngineOptions{Polyphony=1}};
reused.Live(0x99,38,100);
reused.SpeakerStep(1,130.8,0);
reused.Live(0x99,42,100);
reused.SpeakerStep(1,130.8,0);
Expect(reused.SpeakerNoiseRateHz==6150,"Reused slot takes new gate rate immediately");
var drumBuffer=new float[2048];
selectableDrums.Read(drumBuffer,0,drumBuffer.Length);
Expect(Peak(drumBuffer)>0,"Channel 10 sound-card output");
selectableDrums.Stop();
selectableDrums.ClearOverrides();
selectableDrums.Live(0x99,36,100);
var speakerHit=selectableDrums.SpeakerStep(44,130.8,.1);
Expect(speakerHit.Frequency>0&&speakerHit.Count==SpeakerPercussion.PitchedDrum,"Channel 10 PC speaker percussion");
var percussionSpeaker=new Synth{Options=new EngineOptions{Effects=false,SpeakerEnvelope=false}};
percussionSpeaker.Live(0x90,60,100);
percussionSpeaker.Live(0x99,35,100);
var earlyKick=percussionSpeaker.SpeakerStep(1,130.8,.1);
var laterKick=percussionSpeaker.SpeakerStep(400,130.8,.1);
Expect(earlyKick.Frequency>laterKick.Frequency&&laterKick.Count==SpeakerPercussion.PitchedDrum,"PIT kick follows downward sweep and takes priority");
percussionSpeaker.Stop();
percussionSpeaker.Live(0x90,60,100);
percussionSpeaker.Live(0x99,42,100);
bool high=false,low=false;
for(int i=0;i<250;i++){
    var noise=percussionSpeaker.SpeakerStep(5,130.8,.1);
    Expect(noise.Count==SpeakerPercussion.DirectNoise,"Noise uses direct gate, not PIT");
    high|=noise.Frequency==1;low|=noise.Frequency==0;
}
Expect(high&&low,"Noise toggles direct gate");
percussionSpeaker.SpeakerStep(Synth.Rate/4,130.8,.1);
Expect(percussionSpeaker.SpeakerStep(1,130.8,.1).Count>0,"Melody resumes after noise percussion");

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

void CheckInstrumentEditor()
{
    string dir = Path.Combine(Path.GetTempPath(), "BaWaMI-test-" + Guid.NewGuid().ToString("N"));
    try
    {
        var bank = new Presets(dir);
        var piano = bank.Choices().Single(c => c.Program == 5 && c.Msb == 0 && c.Lsb == 0);
        var variant = bank.Choices().Single(c => c.Program == 5 && c.Msb == 8 && c.Lsb == 1);
        var original = bank.Original(piano);
        var other = bank.Original(variant);
        Expect(InstrumentEdits.TryNumber("0,825", out var number) && number == .825, "Decimal comma");
        Expect(!InstrumentEdits.TryNumber("NaN", out _) && !InstrumentEdits.TryNumber("1e999", out _), "Non-finite input");
        Expect(!InstrumentEdits.IsValid("OscWave", 1.5) && !InstrumentEdits.IsValid("LPUsing", 2), "Invalid choices");
        InstrumentEdits.Save(dir,piano,new Dictionary<string,double>{{"VolBoost",.825}});
        bank.Reload();
        Expect(bank.Get(5,0,0)["VolBoost"] == .825, "Saved program survives reload");
        Expect(bank.Get(5,8,1)["VolBoost"] == other["VolBoost"], "Bank variant remains independent");
        InstrumentEdits.Save(dir,variant,new Dictionary<string,double>{{"VolBoost",.75}});
        bank.Reload();
        Expect(bank.Get(5,8,1)["VolBoost"] == .75 && bank.Get(5,0,0)["VolBoost"] == .825, "Independent values");
        InstrumentEdits.Save(dir,piano,new Dictionary<string,double>());
        bank.Reload();
        Expect(bank.Get(5,0,0)["VolBoost"] == original["VolBoost"], "Restore factory program");
        Expect(bank.Get(5,8,1)["VolBoost"] == .75, "Restore does not affect variant");
    }
    finally { if (Directory.Exists(dir)) Directory.Delete(dir,true); }
}
CheckInstrumentEditor();

// Pure detection checks. No driver, hardware access or elevation required.
Expect(SpeakerDetection.HasSpeakerId("ACPI\\PNP0800\\0\0\0"), "PNP system speaker");
Expect(!SpeakerDetection.HasSpeakerId("ACPI\\PNP08001\\0\0\0"), "Reject partial PNP match");
var probeReadings = new long[27];
probeReadings[5] = 1;
Expect(!PcSpeaker.TimerResponded(probeReadings), "No timer transitions");
probeReadings[9] = 0x21;
Expect(PcSpeaker.TimerResponded(probeReadings), "PIT channel 2 transitions");
probeReadings[1] = 2;
Expect(!PcSpeaker.TimerResponded(probeReadings), "Invalid gate readback");
Expect(!PcSpeaker.TimerResponded(Array.Empty<long>()), "Incomplete batch");
foreach (var state in Enum.GetValues<SpeakerState>())
    Expect(new SpeakerCheck(state,"").CanInstall == (state == SpeakerState.MissingDriver), "Install only when missing");

static void CheckSafety()
{
    var policy=new SafetyOptions();
    Expect(policy.LimitPeaks&&policy.BlockDc&&policy.SmoothAttack&&policy.AdaptiveDisplay&&policy.StrictMidi,
        "Playback protection defaults");
    Expect(!policy.Workplace&&!policy.HideGraphics&&!policy.FilterText&&!policy.HideLyrics,"Optional display filters");
    var processor=new AudioSafety();
    float l=1,r=-.5f;
    processor.Process(ref l,ref r,policy);
    Expect(l==AudioSafety.Ceiling&&r==-l/2,"Linked stereo ceiling");
    l=float.NaN;r=1;
    processor.Process(ref l,ref r,policy);
    Expect(l==0&&r==0,"Invalid pair silenced");
    for(int n=0;n<Synth.Rate;n++){
        l=r=.5f;
        processor.Process(ref l,ref r,policy);
    }
    Expect(Math.Abs(l)<.00001&&Math.Abs(r)<.00001,"DC rejection");
    var panel=new CanvasLcd();
    panel.Handle([0x41,16,0x45,0x12,16,0,0,..System.Text.Encoding.ASCII.GetBytes("shit and more text"),0],0);
    panel.Handle([0x41,16,0x45,0x12,16,1,0,..new byte[64],0],0);
    Expect(panel.View(.3,policy with{FilterText=true}).Item1.StartsWith("*** "),"Mask before scroll");
    Expect(panel.View(0,policy with{HideGraphics=true}).Item2==null,"Graphics hidden");
    var hidden=panel.View(0,policy with{Workplace=true});
    Expect(hidden.Item1==""&&hidden.Item2==null,"Workplace mode");
    Expect(panel.View(0).Item2!=null,"Unfiltered graphics preserved");
    string path=Path.GetTempFileName();
    try{
        void Track(params byte[] bytes)=>File.WriteAllBytes(path,
            [77,84,104,100,0,0,0,6,0,0,0,1,1,224,77,84,114,107,0,0,0,(byte)bytes.Length,..bytes]);
        void Reject(){
            try{MidiSong.Load(path);}catch(InvalidDataException){return;}
            throw new Exception("Malformed MIDI accepted");
        }
        Track(0,255,47,0);
        Expect(MidiSong.Load(path).Messages.Count==1,"Valid MIDI");
        Track(0,144,60);
        Reject();
        Track(0,255,81,3,0,0,0,0,255,47,0);
        Reject();
        Track(0,240,3,1);
        Reject();
        Track(0,144,60,96);
        Reject();
        Expect(MidiSong.Load(path,false).Messages.Count==1,"Relaxed missing end marker");
    }finally{File.Delete(path);}
}
CheckSafety();
