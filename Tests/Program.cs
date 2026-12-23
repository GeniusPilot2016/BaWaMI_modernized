using Bawami.Engine;
// Exercise the warning with invented timings so this test does not depend on how fast the test PC is.
var meter=new RealtimeLoadMeter();
void Expect(bool condition,string name){if(!condition)throw new Exception(name);Console.WriteLine("PASS: "+name);}
Expect(!meter.WarningVisible(100),"startup hidden");
meter.Observe(false,300,30,200);
Expect(!meter.WarningVisible(200),"slow idle callback is ignored");
meter.Observe(true,32,30,300);
Expect(!meter.WarningVisible(300),"single delay is not sustained overload");
meter.Observe(true,10,30,400);
meter.Observe(true,30,30,500);
meter.Observe(true,31,30,600);
Expect(!meter.WarningVisible(600),"only two consecutive overruns");
meter.Observe(true,45,30,700);
Expect(meter.WarningVisible(700),"three consecutive callbacks at deadline or worse");
meter.Observe(true,5,30,800);
Expect(meter.WarningVisible(10699),"original ten second warning persistence");
Expect(!meter.WarningVisible(10700),"warning expires at ten seconds");
for(int i=0;i<3;i++)meter.Observe(true,60,30,11000+i*30);
Expect(meter.WarningVisible(11100),"warning can re-trigger");
meter.Reset();
Expect(!meter.WarningVisible(11101),"stop, pause, seek, or disabling clears state");
for(int i=0;i<3;i++)meter.Observe(true,60,30,12000+i*30);
meter.Observe(false,1000,30,12100);
Expect(!meter.WarningVisible(12101),"ending playback hides old warning");
meter.Observe(true,double.NaN,30,12200);
meter.Observe(true,100,0,12201);
Expect(!meter.WarningVisible(12202),"invalid samples cannot trigger warning");
