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

using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Bawami;
public static class ControlTheme
{
    internal static readonly SolidColorBrush SettingsFace = new(Color.FromRgb(240, 240, 240));
    internal static void SettingsCaption(Window window)
    {
        window.SourceInitialized += (_, _) => ApplyNativeWindowColors(window);
    }

    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    private static void ApplyNativeWindowColors(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        // COLORREF is 0x00BBGGRR. Use the supplied light-gray native
        // configuration caption. Unsupported DWM attributes are ignored.
        var color = SettingsFace.Color;
        int lightgray = color.R | (color.G << 8) | (color.B << 16);
        int black = 0x00000000;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref black, sizeof(int));
    }

    static readonly Lazy<ResourceDictionary> MenuStyles=new(()=>new ResourceDictionary{
        Source=new Uri("/BaWaMI;component/ContextMenus.xaml",UriKind.Relative)
    });

    // Context menus open in their own popup, so give them the intended style explicitly.
    public static void StyleMenu(ContextMenu menu)
    {
        if(SystemParameters.HighContrast)return;
        var styles=MenuStyles.Value;
        menu.Style=(Style)styles["MenuRoot"];
        // Popup children have their own visual tree. Give each level the same
        // explicit styles without merging a framework theme into the popup.
        void StyleItems(ItemCollection items)
        {
            foreach(var child in items)
            {
                if(child is Separator line)line.Style=(Style)styles["MenuDivider"];
                else if(child is MenuItem item)
                {
                    item.Style=(Style)styles["MenuEntry"];
                    if(item.HasItems)StyleItems(item.Items);
                }
            }
        }
        StyleItems(menu.Items);
    }

    // Scope the platform templates to the control and its descendants.
    static readonly Lazy<ResourceDictionary> FluentResources=new(()=>new ResourceDictionary{
            Source=new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.xaml",UriKind.Absolute)
    });
    public static void Fluent(Control control)
    {
        var resources=FluentResources.Value;
        control.Resources.MergedDictionaries.Add(resources);
        if(resources[control.GetType()] is Style style)control.Style=style;
    }
}
