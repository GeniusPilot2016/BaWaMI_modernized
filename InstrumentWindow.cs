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

using Bawami.Engine;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
namespace Bawami;
public sealed class InstrumentWindow:Window
{
    public InstrumentChoice? Selected {get;private set;}
    readonly Synth synth;
    InstrumentChoice[] items;
    public InstrumentWindow(MainWindow owner,Synth synth,bool picker)
    {
        this.synth=synth;items=synth.Instruments();ControlTheme.Apply(this);Owner=owner;Title=picker?"Choose MIDI instrument":"Instrument library";Width=740;Height=570;MinWidth=540;MinHeight=350;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dock=new DockPanel{Margin=new Thickness(12)};Content=dock;
        var filters=new DockPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(filters,Dock.Top);dock.Children.Add(filters);
        var search=new TextBox{MinWidth=220};var label=new TextBlock{Text="Find instrument",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};DockPanel.SetDock(label,Dock.Left);filters.Children.Add(label);filters.Children.Add(search);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(buttons,Dock.Bottom);dock.Children.Add(buttons);
        var reload=new Button{Content="Reload presets"};buttons.Children.Add(reload);var choiceButton=new Button{Content=picker?"Select":"Close",IsDefault=true,MinWidth=90};buttons.Children.Add(choiceButton);
        var splitter=new Grid();splitter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});splitter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});dock.Children.Add(splitter);
        var list=new ListBox{ItemsSource=items,Margin=new Thickness(0,0,7,0)};ControlTheme.Fluent(list);splitter.Children.Add(list);
        var detail=MonitorWindow.Table(new[]{("Parameter","Key"),("Value","Value")});Grid.SetColumn(detail,1);splitter.Children.Add(detail);
        void Filter(){var t=search.Text.Trim();list.ItemsSource=items.Where(x=>x.ToString().Contains(t,StringComparison.OrdinalIgnoreCase)).ToArray();}
        void Select(){if(!picker){Close();return;}if(list.SelectedItem is InstrumentChoice item){Selected=item;DialogResult=true;}}
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is InstrumentChoice item)detail.ItemsSource=synth.InstrumentValues(item).OrderBy(x=>x.Key).ToArray();};
        list.MouseDoubleClick+=(_,_)=>{if(picker)Select();};
        choiceButton.Click+=(_,_)=>Select();reload.Click+=(_,_)=>{synth.ReloadPresets();items=synth.Instruments();Filter();};list.SelectedIndex=0;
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
