using Bawami.Engine;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace Bawami;

public sealed partial class MessagesWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)}; readonly MainWindow owner = null!;
    // Preview only the XAML when no runtime services are supplied.
    public MessagesWindow() => InitializeComponent();

    // The MIDI-message window is a rolling view, so do not try to draw the entire history every time.
    public MessagesWindow(MainWindow owner) : this()
    {
      this.owner=owner; Owner=owner;
      System.IO.StreamWriter? writer=null;
      long written=0;
      void StopLog(){
          var file=writer;writer=null;
          try{file?.Dispose();}catch(System.IO.IOException ex){MessageBox.Show(this,ex.Message);}
      }
      log.Checked+=(_,_)=>{
          var dialog=new Microsoft.Win32.SaveFileDialog{FileName="debuglog.txt",Filter=Localization.T("Text files")+"|*.txt"};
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
public sealed class MessageBoard:FrameworkElement
{ public MessageRow[] Rows=Array.Empty<MessageRow>();public bool Colour=true;
 internal static string ActionText(MessageRow m){
     if((m.Status&240) is 128 or 144){
         string volume=m.Type=="Note on"?$"  @ vol {m.B*100/127}%":"";
         string route=m.Slot>=0?$" -> SC {m.Slot:000}":"";
         return $"{Localization.T(m.Type),-8} {Note(m.A),3}{volume,-13}{route}";
     }
     return (m.Status&240) switch{
         176=>$"{Localization.T(m.Type)} {m.A} = {m.B}",192=>$"{Localization.T(m.Type)} {m.A}",
         224=>$"{Localization.T(m.Type)} {m.A+128*m.B-8192}",_=>Localization.T(m.Type)};
 }
 protected override void OnRender(DrawingContext d){
     d.DrawRectangle(Brushes.Black,null,new Rect(RenderSize));
     foreach(var (l,r) in new[]{(1,141),(151,291),(301,999)}){
         L(d,l,39,r,39);d.DrawLine(new Pen(Brushes.DimGray,1),new Point(l,90),new Point(r,90));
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
 static void T(DrawingContext d,double x,double y,string s,double size,Brush b,bool bold=false){if(s.Length==0)return;var f=new FormattedText(s=="Live" ? Localization.T(s) : s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Consolas"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size*.92,b,1);d.DrawText(f,new Point(x,y));}static void L(DrawingContext d,double x1,double y1,double x2,double y2){d.DrawLine(new Pen(Brushes.White,1),new Point(x1,y1),new Point(x2,y2));}
}
