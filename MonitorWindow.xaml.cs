using Bawami.Engine;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace Bawami;

// Compact black, fixed-column diagnostic windows matching the Rev134 internal monitors.
public sealed partial class MonitorWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(120)};

    readonly Synth synth = null!;
    // Preview only the XAML when no runtime services are supplied.
    public MonitorWindow() => InitializeComponent();

    public MonitorWindow(MainWindow owner,Synth synth) : this()
    {
        this.synth=synth; Owner=owner;
        void Refresh(){
            if(synth.TryReadDisplay(()=>{
                board.Voices=synth.VoiceSnapshot();board.Channels=synth.Snapshot(false);
                board.SpeakerSlot=owner.HardwareActive?synth.SpeakerSlot:-1;
            }))board.InvalidateVisual();
        }
        Refresh();timer.Tick+=(_,_)=>Refresh();timer.Start(); Closed+=(_,_)=>timer.Stop();
    }

    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNativeWindowColors();
    }

    private void ApplyNativeWindowColors()
    {
        var handle = new WindowInteropHelper(this).Handle;
        // COLORREF is 0x00BBGGRR. Keep the navy chrome but make its title
        // readable. On older Windows the unsupported color attributes are
        // ignored and the OS draws its normal native caption.
        int black = 0x00000000;
        int white = 0x00FFFFFF;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref black, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref black, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref white, sizeof(int));
    }
}
public sealed class MonitorBoard:FrameworkElement
{
    static readonly Brush White=Brushes.White; static readonly Brush Grey=Brushes.Gray;
    static readonly Brush[] Colours={Brushes.Red,Brushes.DarkOrange,Brushes.Gold,Brushes.GreenYellow,
        Brushes.LawnGreen,Brushes.Lime,Brushes.SpringGreen,Brushes.Turquoise,Brushes.DarkTurquoise,
        Brushes.DeepSkyBlue,Brushes.RoyalBlue,Brushes.MediumBlue,Brushes.BlueViolet,Brushes.Magenta,
        Brushes.DeepPink,Brushes.Crimson};
    static readonly Typeface FontFace=new("Microsoft Sans Serif");
    public int SpeakerSlot=-1;
    static int Row(int index)=>100+20*index+10*(index/4);
    static string PanText(int pan)=>pan==64?"C":Math.Round(Math.Abs(pan-64)*100.0/(pan<64?64:63))+(pan<64?" L":" R");
    static string Controller(int value)=>value==64?"--":value.ToString();
    public VoiceView[] Voices=Array.Empty<VoiceView>(); public ChannelView[] Channels=Array.Empty<ChannelView>();
    // The two columns count different things: synth voices on the left, MIDI channels on the right.
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black,null,new Rect(RenderSize)); double sx=RenderSize.Width/1260.0, sy=RenderSize.Height/644.0; dc.PushTransform(new ScaleTransform(sx,sy));
        L(dc,0,39,410,39,White); L(dc,560,39,1260,39,White);
        void Cell(double x,double y,string value,Brush? ink=null,bool right=false)
        {
            var text=new FormattedText(value is "Off" or "On" ? Localization.T(value) : value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                FontFace,12.5,ink??White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new Point(x-(right?text.Width:text.Width/2),y));
        }
        for(int group=0;group<6;group++){
            int line=90+90*group;
            L(dc,0,line,410,line,Brushes.DimGray);
            if(group<=3)L(dc,560,line,1260,line,Brushes.DimGray);
        }
        for(int i=0;i<24;i++){
            int y=Row(i);
            var v=Voices.FirstOrDefault(x=>x.Voice==i+1);
            Cell(22,y,i.ToString(),null,true);
            Cell(58,y,v?.Stage switch{"Release"=>"Rel","Attack"=>"Att","Sustain"=>"Sus","Decay"=>"Dec",_=>"Off"});
            Cell(102,y,v?.Level.ToString()??"-",null,true);
            Cell(152,y,v==null?"-":PanText(v.Pan),null,true);
            Cell(180,y,v?.Wave??"-");
            Cell(253,y,v?.Frequency.ToString("0")??"-",null,true);
            Cell(313,y,v?.SampleRate.ToString("0")??"-",null,true);
            Cell(363,y,v!=null&&v.Cutoff>0?v.Cutoff.ToString("0"):"-",null,true);
            if(v!=null&&SpeakerSlot==i)dc.DrawRectangle(Brushes.Red,null,new Rect(368,y-1,39,17));
            Cell(384,y,v==null?"-":Note(v.Note));
            if(v==null)continue;
            int ch=v.Channel-1,x=424+ch*8,target=Row(ch)+6;
            var pen=new Pen(Colours[ch],2);
            dc.DrawLine(pen,new Point(412,y+6),new Point(x,y+6));
            dc.DrawLine(pen,new Point(x,y+6),new Point(x,target));
            dc.DrawLine(pen,new Point(x,target),new Point(560,target));
        }
        int[] ends={582,627,662,692,732,762,792,822,872,913,947,982,1012,1042,1072,1103,1133,1163,1193,1223,1253};
        foreach(var c in Channels){
            int ch=c.Number-1;
            object[] fields={c.Number,c.Active,c.Program,c.Sustain?"On":"Off",c.Volume,c.Expression,c.RandomPan?"Rnd":c.Pan.ToString(),c.Mod,
                c.Bend-8192,c.Sensitivity.ToString("0.0#"),c.Glide,c.Reverb,c.Chorus,c.Cut,c.Resonance,
                Controller(c.Attack),Controller(c.Decay),Controller(c.Release),
                Controller(c.Depth),Controller(c.Speed),Controller(c.Delay)};
            for(int j=0;j<fields.Length;j++){
                Brush ink=j==0?Colours[ch]:j==10&&c.Sliding?Brushes.Red:
                    (j is 4 or 5 or 6 or 7 or 11 or 12)?Grey:White;
                Cell(ends[j],Row(ch),fields[j].ToString()!,ink,true);
            }
        }
        T(dc,1145,619,"System mode:",14,Grey); T(dc,1235,619,"◆",15,Brushes.DeepSkyBlue); dc.Pop();
        
    }
    static string Note(int n){string[] names={"C","C#","D","D#","E","F","F#","G","G#","A","A#","B"};return names[Math.Clamp(n,0,127)%12]+(n/12-1);}
    static void T(DrawingContext d,double x,double y,string s,double size,Brush b,bool bold=false){var ft=new FormattedText(Localization.T(s),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Consolas"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size*.78,b,1.0);d.DrawText(ft,new Point(x,y));}
    static void L(DrawingContext d,double x1,double y1,double x2,double y2,Brush b){d.DrawLine(new Pen(b,1),new Point(x1,y1),new Point(x2,y2));}
}
public record MessageRow(double Time,string Source,int Channel,int Status,int A,int B,byte[]? Data=null,long Sequence=0,int Index=-1,int Slot=-1)
{ public string Timestamp=>Time.ToString("F2"); public string Hex=>Data!=null?$"{Status:X2} "+Convert.ToHexString(Data):$"{Status:X2} {A:X2} {B:X2}"; public string Type=>Status==0xff?"Meta "+A.ToString("X2"):Status is 0xf0 or 0xf7?"SysEx":(Status&0xF0) switch{0x80=>"Note off",0x90=>B==0?"Note off":"Note on",0xA0=>"Poly pressure",0xB0=>"Control change",0xC0=>"Program change",0xD0=>"Channel pressure",0xE0=>"Pitch bend",_=>"System"}; }
