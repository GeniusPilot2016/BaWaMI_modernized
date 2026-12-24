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
using Microsoft.Win32;
using NAudio.Wave;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Bawami;
public sealed partial class ExportWindow:Window
{
    readonly MidiSong song = null!;
    readonly Synth source = null!;
    CancellationTokenSource? cancellation;
    internal void CancelRender()=>cancellation?.Cancel();
    // Preview only the XAML when no runtime services are supplied.
    public ExportWindow() => InitializeComponent();

    public ExportWindow(MainWindow owner,MidiSong song,Synth source) : this()
    {
        this.song=song;this.source=source;Owner=owner;
        ControlTheme.SettingsCaption(this);
        ControlTheme.Fluent(progress);
        SongTitle.Text=song.Name;
        destination.Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Path.GetFileNameWithoutExtension(song.Name)+".wav");
        browse.Click+=(_,_)=>{var d=new SaveFileDialog{Filter="Wave audio (*.wav)|*.wav",FileName=Path.GetFileName(destination.Text)};if(d.ShowDialog()==true)destination.Text=d.FileName;};
        start.Click+=async(_,_)=>await Run();cancel.Click+=(_,_)=>{if(cancellation!=null)cancellation.Cancel();else Close();};
        Closing+=(_,e)=>{if(cancellation!=null){cancellation.Cancel();e.Cancel=true;}};
    }

    // The export can take a while; keep the window responsive and let the user cancel it.
    async Task Run()
    {
        string path;try{path=Path.GetFullPath(destination.Text);}catch(Exception e){info.Text=Localization.T(e.Message);return;}
        if(File.Exists(path)&&MessageBox.Show(this,Localization.T("Replace the existing WAV file?"),Localization.T("WAV export"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        var outChannels=channels.SelectedIndex==0?2:1;bool floating=depth.SelectedIndex==1;
        var useLocks=overrides.IsChecked==true;var useMute=mutes.IsChecked==true;var speed=tempo.IsChecked==true?source.Speed:1.0;double tail=release.Value;
        var cts=new CancellationTokenSource();cancellation=cts;start.IsEnabled=false;cancel.Content=Localization.T("Cancel");progress.Value=0;
        try{
            var report=new Progress<double>(p=>{progress.Value=p;info.Text=$"{Localization.T("Rendering…")} {p:F1}%";});
            await AudioExport.Render(song,source,path,null,report,cts.Token,outChannels,floating,useLocks,useMute,speed,tail);
            progress.Value=100;info.Text=Localization.T("WAV exported: ").TrimEnd()+" "+path;
        }catch(OperationCanceledException){info.Text=Localization.T("Export cancelled. Destination left unchanged.");}catch(Exception e){info.Text=Localization.T(e.Message);}
        finally{cancellation=null;cts.Dispose();start.IsEnabled=true;cancel.Content=Localization.T("Close");}
    }
}
