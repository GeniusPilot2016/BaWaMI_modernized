// BaWaMI-modernized - Vibecoded remake of Robbi-985's (aka SomethingUnreal's) original BaWaMI (Basic Waveform MIDI Software Synthesizer).
// Copyright (C) 2026 GeniusPilot2016
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Bawami.Engine;
namespace Bawami;
public sealed class ClassicSurface:FrameworkElement
{
    public event Action<string,int,double>? ActionRequested;
    public ChannelView[] Channels {get;set;}=Array.Empty<ChannelView>();
    public string Status {get;set;}="";
    public string LcdText {get;set;}="";
    public bool[,]? LcdGraphic {get;set;}
    public bool Playing {get;set;}
    public bool Loop {get;set;}
    public bool Hardware {get;set;}
    public bool Stabilize {get;set;}
    public bool CpuLow {get;set;}
    public int HeldVoices {get;set;}
    public int ReleasingVoices {get;set;}
    public int PercussionVoices {get;set;}
    public int VoiceLimit {get;set;}=24;
    public int Mode {get;set;}
    public double Position {get;set;}
    public double Duration {get;set;}
    public double Progress {get;set;}
    static readonly Brush Yellow=Brushes.Yellow, Red=new SolidColorBrush(Color.FromRgb(220,0,0)), Blue=Brushes.Blue, LightBlue=new SolidColorBrush(Color.FromRgb(64,127,255)), Cyan=Brushes.Cyan, Locked=Brushes.Lime, Navy=new SolidColorBrush(Color.FromRgb(0,0,85)), Green=new SolidColorBrush(Color.FromRgb(0,192,0));
    static readonly Pen Frame=new(Yellow,1);
    static readonly Brush InstrumentCyan=new SolidColorBrush(Color.FromRgb(112,255,255)), ReleaseOrange=new SolidColorBrush(Color.FromRgb(255,128,0)), PercussionOrange=new SolidColorBrush(Color.FromRgb(255,192,32));
    static readonly Typeface Font=new(new FontFamily(new Uri(Path.Combine(AppContext.BaseDirectory,"Data","fonts")+Path.DirectorySeparatorChar),"./#mikachan-puchi"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
    static readonly Typeface ControlFont=new("Microsoft Sans Serif");
    static readonly Dictionary<string,BitmapSource> cache=new();
    // Keep legacy player coordinates, but remove the original 10-DIP caption.
    // The native title bar is outside this 640x510-DIP client surface.
    const double LegacyCaptionHeight=10;
    readonly RectangleGeometry bounds=new(new Rect(0,0,640,510));
    Point LegacyPosition(MouseEventArgs e){var p=e.GetPosition(this);return new Point(p.X,p.Y+LegacyCaptionHeight);}
    static string SkinPath=>Path.Combine(AppContext.BaseDirectory,"Data","image","skin","Default");
    public static BitmapSource Asset(string name,bool transparent=false)
    {
        var key=name+(transparent?"#t":"");if(cache.TryGetValue(key,out var img))return img;
        var source=new BitmapImage();source.BeginInit();source.UriSource=new Uri(Path.Combine(SkinPath,name.Replace('/',Path.DirectorySeparatorChar)));source.CacheOption=BitmapCacheOption.OnLoad;source.EndInit();source.Freeze();
        if(!transparent)return cache[key]=source;
        var f=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);int stride=f.PixelWidth*4;var bytes=new byte[stride*f.PixelHeight];f.CopyPixels(bytes,stride,0);
        for(int i=0;i<bytes.Length;i+=4)if(bytes[i]==255&&bytes[i+1]==0&&bytes[i+2]==255)bytes[i+3]=0;else bytes[i+3]=255;
        var result=BitmapSource.Create(f.PixelWidth,f.PixelHeight,96,96,PixelFormats.Bgra32,null,bytes,stride);result.Freeze();return cache[key]=result;
    }
    public ClassicSurface(){RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);MouseLeftButtonDown+=Down;MouseMove+=Move;MouseLeftButtonUp+=Up;MouseRightButtonUp+=Right;}
    void Send(string a,int ch=-1,double v=0)=>ActionRequested?.Invoke(a,ch,v);
    static Rect ChannelRect(int i)=>new((i%8)*56+1+(i>=8?168:0),i>=8?313:83,54,176);
    static Rect NameRect(int i){var r=ChannelRect(i);return new Rect(r.X,r.Y-43,r.Width,37);}
    static uint ClampColor(int v)=>(uint)Math.Clamp(v,0,255);
    void Text(DrawingContext dc,string text,double x,double y,double width,double size,Brush brush,TextAlignment align=TextAlignment.Left,bool wrap=false,bool control=false)
    {
        if(width<=0)return;var f=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,control?ControlFont:Font,size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=width,TextAlignment=align,Trimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis};
        if(wrap)f.MaxLineCount=3;dc.DrawText(f,new Point(x,y));
    }
    static void Rect(DrawingContext d,double x,double y,double w,double h,Brush fill,Pen? pen=null){if(w>0&&h>0)d.DrawRectangle(fill,pen,new Rect(x,y,w,h));}
    void DrawBitmap(DrawingContext dc,string name,double x,double y,double w,double h,bool transparent=false)=>dc.DrawImage(Asset(name,transparent),new Rect(x,y,w,h));
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);dc.PushClip(bounds);dc.PushTransform(new TranslateTransform(0,-LegacyCaptionHeight));
        DrawBitmap(dc,"backmain.bmp",0,10,640,480);Rect(dc,0,490,640,30,Navy);
        Rect(dc,1,20,638,19,Green,Frame);
        // Rev134 documentation: red=held, dark orange=release,
        // green=free, light orange (right)=percussion.
        int limit=Math.Max(1,VoiceLimit);
        int held=Math.Clamp(HeldVoices,0,limit), releasing=Math.Clamp(ReleasingVoices,0,limit-held), drums=Math.Clamp(PercussionVoices,0,limit-held-releasing);
        double unit=636.0/limit;
        if(held>0)Rect(dc,2,21,held*unit,17,Red);
        if(releasing>0)Rect(dc,2+held*unit,21,releasing*unit,17,ReleaseOrange);
        if(drums>0)Rect(dc,638-drums*unit,21,drums*unit,17,PercussionOrange);
        if(held>0&&releasing>0)dc.DrawLine(Frame,new Point(2+held*unit,21),new Point(2+held*unit,38));
        for(int i=0;i<Channels.Length&&i<16;i++)DrawChannel(dc,i,Channels[i]);
        if(!string.IsNullOrWhiteSpace(LcdText)||LcdGraphic!=null){
            Rect(dc,455,43,176,118,Brushes.Black,Frame);
            string content=LcdText;if(content.Length>16){var t=content+"    ";var shift=(int)(Position*4)%t.Length;content=(t+t).Substring(shift,16);}
            Text(dc,content,461,48,164,14,Green,TextAlignment.Center);
            if(LcdGraphic!=null)for(int x=0;x<16;x++)for(int y=0;y<16;y++)Rect(dc,475+x*4,68+y*5,3,4,LcdGraphic[x,y]?Green:new SolidColorBrush(Color.FromRgb(0,34,0)));
            else for(int i=0;i<Math.Min(Channels.Length,16);i++)for(int j=0;j<16;j++)Rect(dc,461+i*10,149-j*5,7,4,j<Channels[i].Level*16?Green:new SolidColorBrush(Color.FromRgb(0,34,0)));
        }
        if(CpuLow)DrawBitmap(dc,"cpulow.bmp",544,45,94,94);
        DrawBitmap(dc,"posback.bmp",5,491,372,27);dc.PushClip(new RectangleGeometry(new Rect(5,491,372*Math.Clamp(Duration>0?Position/Duration:1,0,1),27)));DrawBitmap(dc,"posfront.bmp",5,491,372,27);dc.Pop();
        Text(dc,Status,10,499,360,10,Cyan,TextAlignment.Center,control:true);
        Text(dc,TimeSpan.FromSeconds(Math.Max(0,Position)).ToString(@"mm\:ss\.ff").Replace('.',','),379,490,53,12,Cyan,TextAlignment.Center,control:true);
        Text(dc,$"{Progress*100:F2}%".Replace('.',','),379,505,53,12,Cyan,TextAlignment.Center,control:true);
        ClassicButton(dc,434,498,24,16);DrawBitmap(dc,"icon/mwrewind_"+(Duration>0?"en":"dis")+".bmp",435,499,21,14,true);
        ClassicButton(dc,458,498,16,16);DrawBitmap(dc,"icon/mwplay_"+(Duration>0&&!Playing?"en":"dis")+".bmp",459,499,14,14,true);
        ClassicButton(dc,474,498,16,16);DrawBitmap(dc,"icon/mwstop_"+(Playing?"en":"dis")+".bmp",475,499,14,14,true);
        Rect(dc,498,500,12,12,Brushes.White,new Pen(Brushes.Gray,1));if(Loop){dc.DrawLine(new Pen(Brushes.Black,1.5),new Point(500,505),new Point(503,509));dc.DrawLine(new Pen(Brushes.Black,1.5),new Point(503,509),new Point(508,502));}
        Text(dc,"Loop",514,499,27,12,Cyan,control:true);
        ClassicButton(dc,543,498,24,16,Brushes.LimeGreen);DrawBitmap(dc,"icon/mwconfig.bmp",544,499,21,14,true);
        ClassicButton(dc,573,496,63,22);Text(dc,"Open...",574,500,61,11,Brushes.Black,TextAlignment.Center,true,true);
        dc.Pop(); // Legacy coordinate transform
        dc.Pop(); // Client clip
    }
    void ClassicButton(DrawingContext dc,double x,double y,double w,double h,Brush? fill=null)
    {
        Rect(dc,x,y,w,h,fill??new SolidColorBrush(Color.FromRgb(2,185,194)),new Pen(Brushes.DimGray,1));
        dc.DrawLine(new Pen(Brushes.White,1),new Point(x+.5,y+.5),new Point(x+w-1,y+.5));dc.DrawLine(new Pen(Brushes.White,1),new Point(x+.5,y+.5),new Point(x+.5,y+h-1));
        dc.DrawLine(new Pen(Brushes.Gray,1),new Point(x+w-1,y+.5),new Point(x+w-1,y+h-1));dc.DrawLine(new Pen(Brushes.Gray,1),new Point(x+.5,y+h-1),new Point(x+w-1,y+h-1));
    }
    void DrawChannel(DrawingContext dc,int i,ChannelView c)
    {
        var r=ChannelRect(i);var nr=NameRect(i);Text(dc,c.Drum?"* PERC *":c.Instrument=="Grand Piano"?"Grand\nPiano":c.Instrument,nr.X+1,nr.Y+1,nr.Width-2,12,c.Override.Program.HasValue||c.Override.Drum.HasValue?Locked:InstrumentCyan,TextAlignment.Center,true);
        double x=r.X,y=r.Y,w=r.Width;
        Rect(dc,x+.5,y+.5,w-1,30,Brushes.Black,Frame);
        Rect(dc,x+.5,y+32.5,w-1,14,Brushes.Black,Frame);
        Rect(dc,x+.5,y+47.5,w-1,r.Height-48,Brushes.Black,Frame);
        double cx=x+w/2;
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(127,127,0)),.7),new Point(cx,y+1),new Point(cx,y+30));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(127,127,0)),.7),new Point(cx,y+33),new Point(cx,y+46));
        double mod=Math.Clamp(c.ModulationSemitones/2,-1,1)*24;
        double bend=Math.Clamp(c.BendSemitones/12,-1,1)*24;
        double pan=(c.Pan-64)/64.0*24;
        void Bar(double yy,double v,double height){Rect(dc,Math.Min(cx,cx+v),yy,Math.Abs(v),height,Red);}
        Bar(y+2,mod,13);Bar(y+16,bend,13);Bar(y+34,pan,11);
        if(Math.Abs(c.BendSemitones)>.05)Text(dc,$"{c.BendSemitones:+0.0;-0.0}",x+1,y+15,w-3,9,Cyan,TextAlignment.Center);
        var bottom=y+r.Height-1;var hh=r.Height-48;
        void VBar(double bx,double bw,double v,Brush brush){var height=Math.Clamp(v,0,1)*hh;Rect(dc,bx,bottom-height,bw,height,brush);}
        if(c.Muted){dc.DrawLine(new Pen(Red,1.6),new Point(x+1,y+48),new Point(x+w-1,bottom));dc.DrawLine(new Pen(Red,1.6),new Point(x+w-1,y+48),new Point(x+1,bottom));}
        else if(Mode==2&&!Hardware&&c.Waveform.Length>1){
            int offset=0;if(Stabilize){for(int k=1;k<c.Waveform.Length;k++)if(c.Waveform[k-1]<=0&&c.Waveform[k]>0){offset=k;break;}}var geo=new StreamGeometry();using(var g=geo.Open()){g.BeginFigure(new Point(x+10+c.Waveform[offset]*9,y+50),false,false);for(int j=1;j<c.Waveform.Length;j++)g.LineTo(new Point(x+10+Math.Clamp(c.Waveform[(j+offset)%c.Waveform.Length],-1,1)*9,y+50+hh*j/(c.Waveform.Length-1)),true,false);}dc.DrawGeometry(null,new Pen(Yellow,1),geo);
        }else if(Mode==1&&c.NoteLevels.Length>0){double bw=21.0/c.NoteLevels.Length;for(int j=0;j<c.NoteLevels.Length;j++){double h=hh*Math.Clamp(c.NoteLevels[j],0,1);if(h>0)Rect(dc,x+1+j*bw,bottom-h,Math.Max(1,bw-1),h,Red,Frame);}}
        else VBar(x+2,18,c.Level,Red);
        VBar(x+23,10,c.Volume/127.0,c.Override.Volume.HasValue?Locked:Blue);
        VBar(x+33,10,c.Expression/127.0,c.Override.Expression.HasValue?Locked:LightBlue);
        VBar(x+43,10,1-c.Aftertouch/127.0,Blue);
    }
    string held="";int heldChannel=-1;
    void Down(object sender,MouseButtonEventArgs e)
    {
        Focus();var p=LegacyPosition(e);
        if(p.Y>=491){if(p.X<377){held="seek";CaptureMouse();}else if(p.X>=434&&p.X<458)Send("rewind");else if(p.X>=458&&p.X<474)Send("play");else if(p.X>=474&&p.X<490)Send("stop");else if(p.X>=497&&p.X<542)Send("loop");else if(p.X>=543&&p.X<569)Send("config");else if(p.X>=573)Send("open");return;}
        for(int i=0;i<16;i++){if(NameRect(i).Contains(p)){Send("instrument",i);return;}var r=ChannelRect(i);if(!r.Contains(p))continue;
            if(p.Y<r.Y+31)return;
            if(p.Y<r.Y+47){held="pan";heldChannel=i;CaptureMouse();Send(held,i,Math.Clamp((p.X-r.X)/r.Width,0,1)*127);return;}
            if(p.X<r.X+23){Send("mute",i);return;}
            if(p.X>=r.X+43)return;held=p.X<r.X+33?"volume":"expression";heldChannel=i;CaptureMouse();Send(held,i,Math.Clamp((r.Bottom-p.Y)/(r.Height-48),0,1)*127);return;
        }
    }
    void Move(object s,MouseEventArgs e)
    {
        if(held==""||e.LeftButton!=MouseButtonState.Pressed)return;var p=LegacyPosition(e);
        if(held=="seek")return;
        var r=ChannelRect(heldChannel);Send(held,heldChannel,Math.Clamp(held=="pan"?(p.X-r.X)/r.Width:(r.Bottom-p.Y)/(r.Height-48),0,1)*127);
    }
    void Up(object s,MouseButtonEventArgs e){if(held=="seek"){var p=LegacyPosition(e);Send("seek",-1,Math.Clamp((p.X-5)/372,0,1));}held="";heldChannel=-1;if(IsMouseCaptured)ReleaseMouseCapture();}
    void Right(object s,MouseButtonEventArgs e)
    {
        var p=LegacyPosition(e);for(int i=0;i<16;i++){if(NameRect(i).Contains(p)){Send("instrument",i);return;}var r=ChannelRect(i);if(!r.Contains(p))continue;
            if(p.Y>=r.Y+47&&p.X>=r.X+23&&p.X<r.X+43){Send(p.X<r.X+33?"unlockvolume":"unlockexpression",i);return;}
            if(p.Y>=r.Y+31&&p.Y<r.Y+47){Send("unlockpan",i);return;}Send("channelmenu",i);return;}
        Send("menu");
    }
}
