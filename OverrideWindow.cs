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
using System.Windows.Media;
using System.Windows.Threading;
namespace Bawami;
public sealed class OverrideWindow:Window
{
    readonly Synth synth;readonly Border[] rowBorders=new Border[16];readonly ScrollViewer scroll;readonly CheckBox all;
    readonly string[] fields={"Reverb mix","Chorus mix"};
    readonly Slider[,] sliders=new Slider[16,2];readonly CheckBox[,] locks=new CheckBox[16,2];
    bool syncing;readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(300)};
    public OverrideWindow(MainWindow owner,Synth synth,int channel)
    {
        this.synth=synth;ClassicTheme.Apply(this);Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("ArtworkSlider.xaml",UriKind.Relative)});Owner=owner;Title="Manual channel overrides";Width=435;Height=575;MinWidth=410;MinHeight=360;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dock=new DockPanel{Margin=new Thickness(10)};Content=dock;var bar=new WrapPanel();DockPanel.SetDock(bar,Dock.Top);dock.Children.Add(bar);
        bar.Children.Add(new TextBlock{Text="Drag a slider to override; uncheck to release.",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,8,0)});
        all=new CheckBox{Content="Apply to all channels"};bar.Children.Add(all);var clear=new Button{Content="Clear all locks"};clear.Click+=(_,_)=>{synth.ClearOverrides();Refresh();};bar.Children.Add(clear);
        scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};dock.Children.Add(scroll);
        var panel=new StackPanel();scroll.Content=panel;
        var header=RowGrid();header.Children.Add(new TextBlock{Text="Ch",FontWeight=FontWeights.Bold,Margin=new Thickness(5)});
        for(int j=0;j<2;j++){var text=new TextBlock{Text=fields[j],FontWeight=FontWeights.Bold,Margin=new Thickness(5)};Grid.SetColumn(text,j+1);header.Children.Add(text);}panel.Children.Add(header);
        for(int i=0;i<16;i++){
            int row=i;var border=new Border{Padding=new Thickness(3),Background=i%2==0?Brushes.White:Brushes.AliceBlue,BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(0,0,0,1)};rowBorders[i]=border;var grid=RowGrid();border.Child=grid;panel.Children.Add(border);
            grid.Children.Add(new TextBlock{Text=(i+1).ToString("D2"),FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5)});
            for(int j=0;j<2;j++){
                int col=j;var cell=new DockPanel();Grid.SetColumn(cell,j+1);grid.Children.Add(cell);
                var check=new CheckBox{ToolTip="Lock this parameter",Margin=new Thickness(2)};DockPanel.SetDock(check,Dock.Left);cell.Children.Add(check);locks[i,j]=check;
                var slider=new Slider{Minimum=0,Maximum=127,TickFrequency=1,IsSnapToTickEnabled=true,Style=(Style)FindResource("Rev134OverrideSlider"),AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,AutoToolTipPrecision=0};cell.Children.Add(slider);sliders[i,j]=slider;
                slider.PreviewMouseLeftButtonDown+=(_,e)=>{if(System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt)){Change(row,col,(int)slider.Value);e.Handled=true;}};slider.ValueChanged+=(_,_)=>{if(syncing)return;Change(row,col,(int)slider.Value);};slider.PreviewMouseRightButtonUp+=(_,e)=>{Change(row,col,null);e.Handled=true;};
                check.Click+=(_,_)=>{if(syncing)return;Change(row,col,check.IsChecked==true?(int)slider.Value:null);};
            }
        }
        Refresh();Loaded+=(_,_)=>Select(channel);timer.Tick+=(_,_)=>Refresh();timer.Start();Closed+=(_,_)=>timer.Stop();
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
    static Grid RowGrid(){var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(40)});for(int j=0;j<2;j++)g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(155)});return g;}
    public void Select(int ch){if(ch>=0&&ch<16){rowBorders[ch].BringIntoView();rowBorders[ch].BorderThickness=new Thickness(2);rowBorders[ch].BorderBrush=Brushes.Teal;}}
    static int? Get(ChannelOverride o,int j)=>j==0?o.Reverb:o.Chorus;
    static ChannelOverride Set(ChannelOverride o,int j,int? value)=>j==0?o with{Reverb=value}:o with{Chorus=value};
    void Change(int row,int col,int? value){var state=synth.Overrides();for(int i=0;i<16;i++)if(i==row||all.IsChecked==true||System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))synth.SetOverride(i,Set(state[i],col,value));Refresh();}
    void Refresh()
    {
        syncing=true;var state=synth.Snapshot();
        for(int i=0;i<16;i++){var c=state[i];var live=new[]{c.Reverb,c.Chorus};for(int j=0;j<2;j++){var value=Get(c.Override,j);locks[i,j].IsChecked=value.HasValue;sliders[i,j].Value=value??live[j];sliders[i,j].ToolTip=$"{fields[j]}: {sliders[i,j].Value:F0}";}}
        syncing=false;
    }
}
