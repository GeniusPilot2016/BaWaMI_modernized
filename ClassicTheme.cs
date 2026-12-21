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
using System.Windows.Controls.Primitives;
namespace Bawami;
public static class ClassicTheme
{
    public static readonly Brush Face=new SolidColorBrush(Color.FromRgb(212,208,200));
    public static void Apply(Window window)
    {
        window.Background=Face;window.FontFamily=new FontFamily("Tahoma");window.FontSize=11;window.UseLayoutRounding=true;
        var styles=window.Resources;
        Style Small(Type type){var s=new Style(type);s.Setters.Add(new Setter(Control.FontFamilyProperty,new FontFamily("Tahoma")));s.Setters.Add(new Setter(Control.FontSizeProperty,11.0));return s;}
        var btn=Small(typeof(Button));btn.Setters.Add(new Setter(Control.BackgroundProperty,Face));btn.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,2,6,2)));btn.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(2)));btn.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,21.0));btn.Setters.Add(new Setter(Control.BorderBrushProperty,Brushes.Gray));
        var template=new ControlTemplate(typeof(Button));
        var outer=new FrameworkElementFactory(typeof(Border));outer.Name="outer";outer.SetValue(Border.BorderBrushProperty,Brushes.White);outer.SetValue(Border.BorderThicknessProperty,new Thickness(1,1,0,0));outer.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var inner=new FrameworkElementFactory(typeof(Border));inner.Name="inner";inner.SetValue(Border.BorderBrushProperty,Brushes.DimGray);inner.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,2,2));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));content.Name="content";content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);content.SetValue(FrameworkElement.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));inner.AppendChild(content);outer.AppendChild(inner);template.VisualTree=outer;
        // Reverse the bevel on the template parts so local button colors still work.
        var down=new Trigger{Property=Button.IsPressedProperty,Value=true};
        down.Setters.Add(new Setter(Border.BorderBrushProperty,Brushes.Black,"outer"));
        down.Setters.Add(new Setter(Border.BorderBrushProperty,Brushes.White,"inner"));
        down.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(44,0,0,0)),"inner"));
        down.Setters.Add(new Setter(UIElement.RenderTransformProperty,new TranslateTransform(1,1),"content"));
        template.Triggers.Add(down);
        btn.Setters.Add(new Setter(Control.TemplateProperty,template));styles[typeof(Button)]=btn;
        var cb=Small(typeof(CheckBox));cb.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(2,2,2,2)));styles[typeof(CheckBox)]=cb;
        var radio=Small(typeof(RadioButton));radio.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(2)));styles[typeof(RadioButton)]=radio;
        var combo=Small(typeof(ComboBox));combo.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(2)));combo.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(2)));combo.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,20.0));styles[typeof(ComboBox)]=combo;
        var text=Small(typeof(TextBox));text.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(2)));text.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(2)));styles[typeof(TextBox)]=text;
        var group=Small(typeof(GroupBox));group.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(3)));group.Setters.Add(new Setter(Control.BorderBrushProperty,Brushes.Gray));group.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(5)));styles[typeof(GroupBox)]=group;
    }
}
