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
public sealed partial class InstrumentWindow:Window
{
    public InstrumentChoice? Selected {get;private set;}
    readonly Synth synth = null!;
    InstrumentChoice[] items = Array.Empty<InstrumentChoice>();
    // Preview only the XAML when no runtime services are supplied.
    public InstrumentWindow() => InitializeComponent();

    // The same list is used to browse instruments and to pick one for a channel.
    public InstrumentWindow(MainWindow owner,Synth synth,bool picker) : this()
    {
        this.synth=synth;items=synth.Instruments();Owner=owner;
        if(picker){Title="Choose MIDI instrument";choiceButton.Content="Select";}
        ControlTheme.Fluent(list);ControlTheme.Fluent(detail);
        list.ItemsSource=items;
        void Filter(){var t=search.Text.Trim();list.ItemsSource=items.Where(x=>(x.ToString().Contains(t,StringComparison.OrdinalIgnoreCase)||Localization.T(x.Name).Contains(t,StringComparison.OrdinalIgnoreCase))).ToArray();}
        void Select(){if(!picker){Close();return;}if(list.SelectedItem is InstrumentChoice item){Selected=item;DialogResult=true;}}
        RefreshLanguage = () => {
            var selected = list.SelectedItem;
            Filter();
            if (selected != null && list.Items.Contains(selected)) list.SelectedItem = selected;
        };
        search.TextChanged+=(_,_)=>Filter();
        void RefreshDetails() => detail.ItemsSource = list.SelectedItem is InstrumentChoice item
            ? synth.InstrumentValues(item).OrderBy(x => x.Key)
                .Select(x => new { Key = Localization.T(InstrumentsSettings.ParameterName(x.Key)), x.Value })
                .ToArray() : null;
        list.SelectionChanged+=(_,_)=>RefreshDetails();
        Activated+=(_,_)=>RefreshDetails();
        list.MouseDoubleClick+=(_,_)=>{if(picker)Select();};
        choiceButton.Click+=(_,_)=>Select();reload.Click+=(_,_)=>{synth.ReloadPresets();items=synth.Instruments();Filter();};list.SelectedIndex=0;
    }

    internal Action RefreshLanguage { get; } = () => { };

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
