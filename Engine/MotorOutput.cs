using System.IO.Ports;
namespace Bawami.Engine;

internal sealed class MotorOutput : IDisposable
{
    Thread? worker;
    volatile bool stop;
    volatile string status="Disconnected";
    public string Status=>status;
    public bool Active=>worker?.IsAlive==true&&!stop;
    public volatile MotorConfig Config=new();
    sealed record Test(int Motor,int Speed,long Until);
    volatile Test? test;
    // A calibration request expires fairly quickly, in case the GUI stops talking to us.
    public void Calibrate(int motor,int speed)=>test=new(motor,Math.Clamp(speed,0,511),Environment.TickCount64+300);
    public void EndCalibration()=>test=null;
    public void Connect(Synth synth,string port)
    {
        if(worker?.IsAlive==true||string.IsNullOrWhiteSpace(port))return;
        stop=false;status="Connecting…";
        worker=new Thread(()=>Run(synth,port)){IsBackground=true,Name="BaWaMI motor serial output"};
        worker.Start();
    }
    public void Disconnect(){stop=true;test=null;}
    public void Dispose(){Disconnect();worker?.Join(500);}
    // Wait for the firmware to identify itself before asking any motors to do anything.
    void Run(Synth synth,string name)
    {
        try{
            using var port=new SerialPort(name,115200){ReadTimeout=180,WriteTimeout=100,DtrEnable=true};
            port.Open();
            long timeout=Environment.TickCount64+5000;
            bool ready=false;
            while(!stop&&Environment.TickCount64<timeout){
                port.WriteLine("BWM?");
                try{if(port.ReadLine().Trim()=="BWM1"){ready=true;break;}}
                catch(TimeoutException){}
            }
            if(!ready&&!stop)throw new InvalidOperationException("No BWM1 firmware response");
            status="Connected to "+name;
            double[] notes=new double[16];
            int[] values=new int[4];
            string last="";long sent=0;
            try{
                while(!stop){
                    var cfg=Config;
                    var manual=test;
                    Array.Clear(values);
                    if(manual!=null){
                        if(Environment.TickCount64<manual.Until)values[manual.Motor]=manual.Speed;
                    }else{
                        synth.MotorNotes(notes);
                        for(int i=0;i<4;i++){
                            int route=cfg.Route(i);
                            int ch=route-1;
                            if(route==-1){
                                int other=cfg.Route(i^1);
                                int skip=(i%2==1&&other==-1)?1:0;
                                for(int k=0;k<16;k++){
                                    if(notes[k]<=0||other==k+1)continue;
                                    if(skip--==0){ch=k;break;}
                                }
                            }
                            if(ch<0||ch>=16||notes[ch]<=0)continue;
                            values[i]=i<2?(i==0?cfg.A:cfg.B).Speed(notes[ch]):Math.Clamp((int)Math.Round(notes[ch]),1,4000);
                        }
                    }
                    string line=FormattableString.Invariant($"M {values[0]} {values[1]} {values[2]} {values[3]}");
                    // Send the latest speeds on change, and repeat them regularly even during uneventful bits of the song.
                    if(line!=last||Environment.TickCount64-sent>=80){
                        port.WriteLine(line);sent=Environment.TickCount64;last=line;
                    }
                    Thread.Sleep(6);
                }
            }finally{port.WriteLine("M 0 0 0 0");}
            status="Disconnected";
        }catch(Exception ex){status=ex.Message;}
        finally{test=null;}
    }
}
