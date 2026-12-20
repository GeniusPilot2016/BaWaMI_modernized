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
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Bawami.Engine;
namespace Bawami;
public sealed class MonitorWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(120)};
    public MonitorWindow(MainWindow owner,Synth synth)
    {
        ClassicTheme.Apply(this);Owner=owner;Title="Internal view — Sound + MIDI channels";Width=1100;Height=590;MinWidth=810;MinHeight=370;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(10)};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var voiceGrid=Table(new[]{("Voice","Voice"),("MIDI ch","Channel"),("Note","Note"),("Envelope","Stage"),("Waveform","Wave"),("Hz","Frequency"),("Level %","Level"),("Pan","Pan")});
        var channelGrid=Table(new[]{("Channel","Number"),("Instrument","Instrument"),("Active","Active"),("Volume","Volume"),("Expression","Expression"),("Pan","Pan"),("Bend","Bend"),("Mod","Mod"),("Reverb","Reverb"),("Chorus","Chorus"),("Muted","Muted")});
        grid.Children.Add(Section("SOUND VOICES",voiceGrid));var right=Section("MIDI CHANNELS",channelGrid);Grid.SetColumn(right,2);grid.Children.Add(right);Content=grid;
        timer.Tick+=(_,_)=>{voiceGrid.ItemsSource=synth.VoiceSnapshot();channelGrid.ItemsSource=synth.Snapshot();};timer.Start();Closed+=(_,_)=>timer.Stop();
    }
    internal static DockPanel Section(string text,UIElement content){var p=new DockPanel();var heading=new TextBlock{Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(3,5,0,8)};DockPanel.SetDock(heading,Dock.Top);p.Children.Add(heading);p.Children.Add(content);return p;}
    internal static DataGrid Table(IEnumerable<(string,string)> columns){var t=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false};foreach(var (label,prop) in columns)t.Columns.Add(new DataGridTextColumn{Header=label,Binding=new System.Windows.Data.Binding(prop),Width=DataGridLength.Auto});return t;}
}
public record MessageRow(double Time,string Source,int Channel,int Status,int A,int B,byte[]? Data=null)
{
    public string Timestamp=>Time.ToString("F3");
    public string Hex=>Data!=null?$"{Status:X2} "+Convert.ToHexString(Data):$"{Status:X2} {A:X2} {B:X2}";
    public string Type=>Status==0xff?"Meta "+A.ToString("X2"):Status is 0xf0 or 0xf7?"SysEx":(Status&0xF0) switch{0x80=>"Note off",0x90=>B==0?"Note off":"Note on",0xA0=>"Poly pressure",0xB0=>"Control change",0xC0=>"Program change",0xD0=>"Channel pressure",0xE0=>"Pitch bend",_=>"System"};
}
public sealed class MessagesWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(150)};
    public MessagesWindow(MainWindow owner)
    {
        ClassicTheme.Apply(this);Owner=owner;Title="Internal view — MIDI messages";Width=750;Height=560;MinWidth=500;MinHeight=300;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=MonitorWindow.Table(new[]{("Time (s)","Timestamp"),("Source","Source"),("Channel","Channel"),("Type","Type"),("Hex bytes","Hex"),("Data 1","A"),("Data 2","B")});
        var dock=new DockPanel{Margin=new Thickness(10)};var bar=new WrapPanel();
        var pause=new CheckBox{Content="Pause monitor"};bar.Children.Add(pause);var notes=new CheckBox{Content="Show note messages",IsChecked=true};bar.Children.Add(notes);var live=new CheckBox{Content="Live input only"};bar.Children.Add(live);var follow=new CheckBox{Content="Follow latest",IsChecked=true};bar.Children.Add(follow);
        var clear=new Button{Content="Clear"};clear.Click+=(_,_)=>{owner.ClearLog();grid.ItemsSource=Array.Empty<MessageRow>();};bar.Children.Add(clear);
        DockPanel.SetDock(bar,Dock.Top);dock.Children.Add(bar);dock.Children.Add(grid);Content=dock;
        timer.Tick+=(_,_)=>{if(pause.IsChecked==true)return;var rows=owner.ReadLog().Where(m=>(notes.IsChecked==true||((m.Status&240)!=0x80&&(m.Status&240)!=0x90))&&(live.IsChecked!=true||m.Source=="Live")).ToArray();grid.ItemsSource=rows;if(follow.IsChecked==true&&rows.Length>0)grid.ScrollIntoView(rows[^1]);};
        timer.Start();Closed+=(_,_)=>timer.Stop();
    }
}
public sealed class ScopeWindow:Window
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    public ScopeWindow(MainWindow owner,Synth synth)
    {
        ClassicTheme.Apply(this);Owner=owner;Title="Waveform and channel levels";Width=720;Height=440;MinWidth=500;MinHeight=330;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dock=new DockPanel{Margin=new Thickness(12)};var text=new TextBlock{Text="Mixed audio waveform",Margin=new Thickness(0,0,0,8),FontWeight=FontWeights.SemiBold};
        DockPanel.SetDock(text,Dock.Top);dock.Children.Add(text);
        var grid=new Grid();grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(105)});
        var plot=new ScopePlot();grid.Children.Add(plot);
        var levels=new UniformGrid{Columns=16,Rows=1,Margin=new Thickness(0,8,0,0)};Grid.SetRow(levels,1);grid.Children.Add(levels);
        var bars=new ProgressBar[16];
        for(int i=0;i<16;i++){var p=new DockPanel{Margin=new Thickness(2)};var label=new TextBlock{Text=(i+1).ToString(),HorizontalAlignment=HorizontalAlignment.Center};DockPanel.SetDock(label,Dock.Bottom);p.Children.Add(label);bars[i]=new ProgressBar{Orientation=Orientation.Vertical,Maximum=1,Foreground=Brushes.DarkCyan};p.Children.Add(bars[i]);levels.Children.Add(p);}
        dock.Children.Add(grid);Content=dock;
        timer.Tick+=(_,_)=>{plot.Hardware=owner.HardwareActive;plot.Update(synth.Scope());var state=synth.Snapshot();for(int i=0;i<16;i++)bars[i].Value=state[i].Level;text.Text=owner.HardwareActive?"PC speaker active — MIDI channel levels only":"NAudio mixed waveform • 44.1 kHz";};
        timer.Start();Closed+=(_,_)=>timer.Stop();
    }
}
