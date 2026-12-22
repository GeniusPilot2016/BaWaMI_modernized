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
public sealed partial class OverrideWindow:Window
{
    readonly Synth synth = null!;readonly Border[] rowBorders=new Border[16];
    readonly string[] fields={"Reverb mix","Chorus mix"};
    readonly Slider[,] sliders=new Slider[16,2];readonly CheckBox[,] locks=new CheckBox[16,2];
    bool syncing;readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(300)};
    // Preview only the XAML when no runtime services are supplied.
    public OverrideWindow() => InitializeComponent();

    public OverrideWindow(MainWindow owner,Synth synth,int channel) : this()
    {
        this.synth=synth;Owner=owner;
        clear.Click+=(_,_)=>{synth.ClearOverrides();Refresh();};
        var rows=new[]{Channel1,Channel2,Channel3,Channel4,Channel5,Channel6,Channel7,Channel8,Channel9,Channel10,Channel11,Channel12,Channel13,Channel14,Channel15,Channel16};
        for(int i=0;i<rows.Length;i++){
            int row=i;
            var controls=rows[i];
            rowBorders[i]=controls.Frame;
            for(int j=0;j<2;j++){
                int col=j;
                var check=locks[i,j]=j==0?controls.ReverbLock:controls.ChorusLock;
                var slider=sliders[i,j]=j==0?controls.ReverbValue:controls.ChorusValue;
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
