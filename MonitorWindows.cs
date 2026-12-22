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
public sealed class MonitorWindow:Window
{
    internal static DataGrid Table(IEnumerable<(string,string)> columns){var t=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false};ControlTheme.Fluent(t);foreach(var (label,prop) in columns)t.Columns.Add(new DataGridTextColumn{Header=label,Binding=new System.Windows.Data.Binding(prop),Width=DataGridLength.Auto});return t;}

    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(120)};
    readonly MonitorBoard board=new();
    readonly Synth synth;
    public MonitorWindow(MainWindow owner,Synth synth)
    {
        this.synth=synth; Owner=owner; Title="Internal: Sound + MIDI Channels"; Width=1040; Height=600; MinWidth=820; MinHeight=500; Background=Brushes.Black; WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Content=board;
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
sealed class MonitorBoard:FrameworkElement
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
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black,null,new Rect(RenderSize)); double sx=RenderSize.Width/1260.0, sy=RenderSize.Height/644.0; dc.PushTransform(new ScaleTransform(sx,sy));
        T(dc,154,13,"Sound Channels",16,White,true); T(dc,853,13,"MIDI Channels",16,White,true); L(dc,0,39,410,39,White); L(dc,560,39,1260,39,White);
        void Cell(double x,double y,string value,Brush? ink=null,bool right=false)
        {
            var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                FontFace,11.8,ink??White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new Point(x-(right?text.Width:text.Width/2),y));
        }
        void Header(int x,string top,string bottom=""){
            if(top.Length>0)Cell(x,50,top);
            if(bottom.Length>0)Cell(x,67,bottom);
        }
        Header(20,"Chan","#");Header(58,"Note","Env");Header(94,"Vol","[%]");Header(139,"Pan","[%]");
        Header(205,"Oscillator:");Header(180,"","Wave");Header(236,"","Freq");
        Header(289,"Sample","Rate");Header(344,"LPF","Freq");Header(384,"MIDI","Note");
        Header(580,"Chan","#");Header(616,"Poly");Header(650,"Prog","Num");Header(684,"Sust","Ped");
        Header(721,"Vol");Header(752,"Exp");Header(781,"Pan");Header(811,"Mod");
        Header(858,"Pitch","Bend");Header(899,"PB","Sens");Header(935,"Ptm","(ms)");
        Header(971,"Rvb");Header(1001,"Chr");Header(1046,"Filter:");Header(1030,"","Cut");Header(1061,"","Res");
        Header(1126,"Envelope:");Header(1095,"","Att");Header(1125,"","Dec");Header(1155,"","Rel");
        Header(1214,"Vibrato:");Header(1186,"","Dep");Header(1216,"","Spd");Header(1246,"","Del");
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
    static void T(DrawingContext d,double x,double y,string s,double size,Brush b,bool bold=false){var ft=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Consolas"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size*.78,b,1.0);d.DrawText(ft,new Point(x,y));}
    static void L(DrawingContext d,double x1,double y1,double x2,double y2,Brush b){d.DrawLine(new Pen(b,1),new Point(x1,y1),new Point(x2,y2));}
}
public record MessageRow(double Time,string Source,int Channel,int Status,int A,int B,byte[]? Data=null,long Sequence=0,int Index=-1,int Slot=-1)
{ public string Timestamp=>Time.ToString("F2"); public string Hex=>Data!=null?$"{Status:X2} "+Convert.ToHexString(Data):$"{Status:X2} {A:X2} {B:X2}"; public string Type=>Status==0xff?"Meta "+A.ToString("X2"):Status is 0xf0 or 0xf7?"SysEx":(Status&0xF0) switch{0x80=>"Note off",0x90=>B==0?"Note off":"Note on",0xA0=>"Poly pressure",0xB0=>"Control change",0xC0=>"Program change",0xD0=>"Channel pressure",0xE0=>"Pitch bend",_=>"System"}; }
public sealed class MessagesWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)}; readonly MessageBoard board=new(); readonly MainWindow owner;
    public MessagesWindow(MainWindow owner)
    { this.owner=owner; Owner=owner; Title="Internal: MIDI Messages"; Width=850; Height=630; MinWidth=740; MinHeight=500; Background=Brushes.Black; WindowStartupLocation=WindowStartupLocation.CenterOwner;
      var root=new Canvas{Width=1000,Height=700,Background=Brushes.Black};
      ControlTheme.ApplyControls(root);
      board.Width=1000;board.Height=700;root.Children.Add(board);
      CheckBox Option(string label,int x,int y,bool enabled){
          var box=new CheckBox{Content=label,IsChecked=enabled,Foreground=Brushes.White,
              FontFamily=new FontFamily("Microsoft Sans Serif"),FontSize=12,Margin=new Thickness(0)};
          Canvas.SetLeft(box,x);Canvas.SetTop(box,y);root.Children.Add(box);return box;
      }
      var log=Option("Send text to log file",620,68,false);
      var col=Option("Colour text by message type",790,47,true);
      var notes=Option("Show Note On/Off messages",790,68,true);
      Content=new Viewbox{Stretch=Stretch.Uniform,Child=root,VerticalAlignment=VerticalAlignment.Top};
      System.IO.StreamWriter? writer=null;
      long written=0;
      void StopLog(){
          var file=writer;writer=null;
          try{file?.Dispose();}catch(System.IO.IOException ex){MessageBox.Show(this,ex.Message);}
      }
      log.Checked+=(_,_)=>{
          var dialog=new Microsoft.Win32.SaveFileDialog{FileName="debuglog.txt",Filter="Text files|*.txt"};
          if(dialog.ShowDialog(this)!=true){log.IsChecked=false;return;}
          try{
              writer=new System.IO.StreamWriter(dialog.FileName);
              written=owner.ReadLog().LastOrDefault()?.Sequence??0;
          }catch(Exception ex){log.IsChecked=false;MessageBox.Show(this,ex.Message);}
      };
      log.Unchecked+=(_,_)=>StopLog();
      timer.Tick+=(_,_)=>{
          var rows=owner.ReadLog();
          if(writer!=null)try{
              foreach(var m in rows)if(m.Sequence>written){
                  writer.WriteLine($"{m.Time:F3} {m.Source} {m.Index} {m.Hex} {MessageBoard.ActionText(m)}");
                  written=m.Sequence;
              }
              writer.Flush();
          }catch(Exception ex){log.IsChecked=false;MessageBox.Show(this,ex.Message);}
          board.Rows=rows.Reverse().Where(m=>notes.IsChecked==true||(m.Status&240) is not (128 or 144)).Take(39).ToArray();
          board.Colour=col.IsChecked==true;board.InvalidateVisual();
      };
      timer.Start();Closed+=(_,_)=>{timer.Stop();StopLog();};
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
sealed class MessageBoard:FrameworkElement
{ public MessageRow[] Rows=Array.Empty<MessageRow>();public bool Colour=true;
 internal static string ActionText(MessageRow m){
     if((m.Status&240) is 128 or 144){
         string volume=m.Type=="Note on"?$"  @ vol {m.B*100/127}%":"";
         string route=m.Slot>=0?$" -> SC {m.Slot:000}":"";
         return $"{m.Type,-8} {Note(m.A),3}{volume,-13}{route}";
     }
     return (m.Status&240) switch{
         176=>$"Control change {m.A} = {m.B}",192=>$"Program change {m.A}",
         224=>$"Pitch bend {m.A+128*m.B-8192}",_=>m.Type};
 }
 protected override void OnRender(DrawingContext d){
     d.DrawRectangle(Brushes.Black,null,new Rect(RenderSize));
     T(d,8,10,"Playback Position",15,Brushes.White,true);
     T(d,171,10,"Raw Message",15,Brushes.White,true);
     T(d,580,10,"Interpreted Meaning",15,Brushes.White,true);
     foreach(var (l,r) in new[]{(1,141),(151,291),(301,999)}){
         L(d,l,39,r,39);d.DrawLine(new Pen(Brushes.DimGray,1),new Point(l,90),new Point(r,90));
     }
     string[] h={"Time","Event","Data","Data","Msg","MIDI","Action"};
     string[] sub={"","Index","1","2","","ch #",""};
     int[] x={24,89,153,203,254,310,417};
     for(int i=0;i<h.Length;i++){
         T(d,x[i],51,h[i],14,Brushes.White);
         T(d,x[i],68,sub[i],14,Brushes.White);
     }
     for(int i=0;i<Rows.Length;i++){
         var m=Rows[i];int y=108+i*15;
         Brush c=!Colour?Brushes.White:(m.Status&240) switch{
             128 or 144=>Brushes.LimeGreen,176=>Brushes.Cyan,192=>Brushes.Yellow,
             224=>Brushes.Orange,240=>Brushes.Violet,_=>Brushes.White};
         long t=(long)(m.Time*100);
         T(d,10,y,$"{t/6000:00}:{t/100%60:00},{t%100:00}",13,c);
         T(d,82,y,m.Index<0?"Live":$"{m.Index,6}",13,c);
         T(d,158,y,$"{m.A,3}",13,c);T(d,208,y,$"{m.B,3}",13,c);
         T(d,258,y,$"{m.Status,3}",13,c);
         if(m.Channel>0)T(d,315,y,$"{m.Channel,2}",13,c);
         T(d,360,y,ActionText(m),13,c);
     }
 }
 static string Note(int n){string[] a={"C","C#","D","D#","E","F","F#","G","G#","A","A#","B"};return a[n%12]+(n/12-1);}
 static void T(DrawingContext d,double x,double y,string s,double size,Brush b,bool bold=false){if(s.Length==0)return;var f=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Consolas"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size*.78,b,1);d.DrawText(f,new Point(x,y));}static void L(DrawingContext d,double x1,double y1,double x2,double y2){d.DrawLine(new Pen(Brushes.White,1),new Point(x1,y1),new Point(x2,y2));}
}
