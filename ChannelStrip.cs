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

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Bawami.Engine;
namespace Bawami;
public sealed class ScopePlot : FrameworkElement
{
    float[] samples=Array.Empty<float>();
    public bool Hardware {get;set;}
    public bool Classic {get;set;}
    public void Update(float[] values){samples=values;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        var w=ActualWidth;var h=ActualHeight;if(w<=0||h<=0)return;
        dc.DrawRectangle(Classic?Brushes.Black:new SolidColorBrush(Color.FromRgb(10,24,29)),Classic?new Pen(Brushes.Gray,1):null,new Rect(0,0,w,h));
        var grid=new Pen(new SolidColorBrush(Color.FromRgb(34,64,65)),.6);
        if(!Classic)for(int i=1;i<8;i++)dc.DrawLine(grid,new Point(w*i/8,0),new Point(w*i/8,h));
        if(!Classic)for(int i=1;i<4;i++)dc.DrawLine(grid,new Point(0,h*i/4),new Point(w,h*i/4));
        if(Hardware||samples.Length<2)return;
        var geometry=new StreamGeometry();
        using(var ctx=geometry.Open()){ctx.BeginFigure(new Point(0,h*(.5-samples[0]*.47)),false,false);
            for(int i=1;i<samples.Length;i++)ctx.LineTo(new Point(w*i/(samples.Length-1),h*(.5-Math.Clamp(samples[i],-1,1)*.47)),true,false);}
        dc.DrawGeometry(null,new Pen(Classic?Brushes.White:Brushes.MediumAquamarine,Classic?.8:1.2),geometry);
    }
}
public sealed class ChannelStrip:Border
{
    readonly TextBlock name,channel,notes;
    readonly Meter meters;
    readonly Button instrument;
    public event Action? SelectInstrument;
    public event Action? ToggleMute;
    public event Action<string,double>? Change;
    public event Action? OverrideDialog;
    public event Action? Unlock;
    public event Action? Percussion;
    public ChannelStrip(int index)
    {
        Margin=new Thickness(3);CornerRadius=new CornerRadius(5);BorderThickness=new Thickness(1);BorderBrush=Brush("#4B6471");Background=Brush("#20343F");Padding=new Thickness(4);
        var grid=new Grid();
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(42)});
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        channel=new TextBlock{Text=$"CH {index+1:D2}",Foreground=Brush("#A5C2C9"),FontWeight=FontWeights.Medium,FontFamily=new FontFamily("Consolas"),HorizontalAlignment=HorizontalAlignment.Center};
        grid.Children.Add(channel);
        name=new TextBlock{Text="Grand Piano",TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,FontSize=11,Foreground=Brush("#D9E9E6"),VerticalAlignment=VerticalAlignment.Center};
        instrument=new Button{Content=name,Margin=new Thickness(0,1,0,2),Padding=new Thickness(1),BorderBrush=Brush("#536C76"),Background=Brush("#304854"),ToolTip="Select and lock instrument"};
        instrument.Click+=(_,_)=>SelectInstrument?.Invoke();Grid.SetRow(instrument,1);grid.Children.Add(instrument);
        meters=new Meter{MinHeight=105};Grid.SetRow(meters,2);grid.Children.Add(meters);
        meters.MouseLeftButtonDown+=(_,e)=>{var p=e.GetPosition(meters);var action=meters.Hit(p);if(action.Item1=="mute")ToggleMute?.Invoke();else Change?.Invoke(action.Item1,action.Item2);};
        notes=new TextBlock{Text="0 notes",Foreground=Brush("#A3B8BF"),FontSize=10,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,2,0,0)};Grid.SetRow(notes,3);grid.Children.Add(notes);
        var menu=new ContextMenu();
        void Item(string label,Action act){var m=new MenuItem{Header=label};m.Click+=(_,_)=>act();menu.Items.Add(m);}
        Item("Select instrument…",()=>SelectInstrument?.Invoke());Item("Mute / unmute",()=>ToggleMute?.Invoke());Item("Toggle percussion mode",()=>Percussion?.Invoke());menu.Items.Add(new Separator());Item("Override parameters…",()=>OverrideDialog?.Invoke());Item("Clear overrides",()=>Unlock?.Invoke());ControlTheme.StyleMenu(menu);ContextMenu=menu;
        Child=grid;
    }
    static SolidColorBrush Brush(string code)=>(SolidColorBrush)new BrushConverter().ConvertFromString(code)!;
    // Copy the latest channel state into the controls, rather than having each meter ask the synth separately.
    public void Update(ChannelView data,int mode)
    {
        name.Text=data.Instrument;name.Foreground=data.Override.Program.HasValue||data.Override.Drum.HasValue?Brush("#A9F4BF"):Brush("#D9E9E6");
        channel.Text=$"CH {data.Number:D2}"+(data.Muted?" • M":"");notes.Text=data.Muted?"MUTED":$"{data.Active} notes";
        meters.Value=data;meters.Mode=mode;meters.InvalidateVisual();
    }
    sealed class Meter:FrameworkElement
    {
        public ChannelView? Value;public int Mode;
        static readonly Brush Back=Brush("#0D1F28"),GridBrush=Brush("#314B56"),Active=Brush("#EEAA53"),Cyan=Brush("#70C9D0"),Green=Brush("#A3D9A3"),TextBrush=Brush("#B2C8CF");
        public (string,double) Hit(Point p)
        {
            var h=ActualHeight;var w=ActualWidth;if(p.Y<34)return ("pan",Math.Clamp(p.X/w,0,1)*127);
            if(p.X<w*.34)return ("mute",0);
            double amount=Math.Clamp((h-13-p.Y)/Math.Max(1,h-48),0,1)*127;
            return p.X<w*.65?("volume",amount):("expression",amount);
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w=ActualWidth,h=ActualHeight;if(w<10||h<55)return;
            dc.DrawRoundedRectangle(Back,new Pen(GridBrush,1),new Rect(0,0,w,h),2,2);
            var v=Value;if(v==null)return;
            void Line(double y,double pos,Brush brush){dc.DrawLine(new Pen(GridBrush,1),new Point(6,y),new Point(w-6,y));var x=6+(w-12)*Math.Clamp(pos,0,1);dc.DrawEllipse(brush,null,new Point(x,y),2.7,2.7);}
            Line(6,v.Mod/127.0,v.Override.Mod.HasValue?Green:Active);Line(17,v.Bend/16383.0,Active);Line(28,v.Pan/127.0,v.Override.Pan.HasValue?Green:Cyan);
            double y0=35,y1=h-14,barH=Math.Max(1,y1-y0);
            void Bar(double x,double width,double level,Brush brush,string label)
            {
                dc.DrawRectangle(GridBrush,null,new Rect(x,y0,width,barH));dc.DrawRectangle(brush,null,new Rect(x,y1-barH*Math.Clamp(level,0,1),width,barH*Math.Clamp(level,0,1)));
                var text=new FormattedText(label,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Consolas"),9,TextBrush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text,new Point(x+(width-text.Width)/2,h-12));
            }
            if(Mode==0||v.Muted)Bar(5,w*.28,v.Muted?0:v.Level,Active,"N");
            else {
                double bw=w*.28;
                Bar(5,bw,0,Active,"N");
                if(Mode==1&&v.NoteLevels.Length>0){double nw=bw/v.NoteLevels.Length;for(int i=0;i<v.NoteLevels.Length;i++){var amount=v.NoteLevels[i];dc.DrawRectangle(Active,null,new Rect(5+i*nw,y1-barH*amount,Math.Max(.5,nw-.7),barH*amount));}}
                if(Mode==2&&v.Waveform.Length>1){var g=new StreamGeometry();using(var ctx=g.Open()){ctx.BeginFigure(new Point(5+bw*(.5+v.Waveform[0]*.48),y0),false,false);for(int i=1;i<v.Waveform.Length;i++)ctx.LineTo(new Point(5+bw*(.5+Math.Clamp(v.Waveform[i],-1,1)*.48),y0+barH*i/(v.Waveform.Length-1)),true,false);}dc.DrawGeometry(null,new Pen(Active,1),g);}
            }
            Bar(w*.38,w*.24,v.Volume/127.0,v.Override.Volume.HasValue?Green:Cyan,"V");Bar(w*.69,w*.24,v.Expression/127.0,v.Override.Expression.HasValue?Green:Cyan,"E");
            for(int i=1;i<5;i++){double y=y0+barH*i/5;dc.DrawLine(new Pen(Back,.8),new Point(5,y),new Point(w-5,y));}
            if(v.Muted)dc.DrawLine(new Pen(Brushes.IndianRed,2),new Point(4,y0),new Point(w-4,y1));
        }
    }
}
