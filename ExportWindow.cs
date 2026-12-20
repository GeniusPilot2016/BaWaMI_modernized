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
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;
using Microsoft.Win32;
using Bawami.Engine;
namespace Bawami;
public sealed class ExportWindow:Window
{
    readonly MidiSong song;readonly Synth source;
    readonly TextBox destination;
    readonly ComboBox depth,channels;
    readonly Slider release;
    readonly CheckBox overrides,mutes,tempo;
    readonly ProgressBar progress;
    readonly TextBlock info;
    readonly Button start,cancel;
    CancellationTokenSource? cancellation;
    public ExportWindow(MainWindow owner,MidiSong song,Synth source)
    {
        this.song=song;this.source=source;Owner=owner;Title="Convert MIDI to WAV";Width=600;Height=380;ClassicTheme.Apply(this);MinWidth=530;MinHeight=340;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new StackPanel{Margin=new Thickness(16)};Content=panel;
        panel.Children.Add(new TextBlock{Text=song.Name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(4,0,4,8)});
        var pathRow=new DockPanel();var browse=new Button{Content="Browse…"};DockPanel.SetDock(browse,Dock.Right);pathRow.Children.Add(browse);destination=new TextBox{Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Path.GetFileNameWithoutExtension(song.Name)+".wav")};pathRow.Children.Add(destination);panel.Children.Add(pathRow);
        browse.Click+=(_,_)=>{var d=new SaveFileDialog{Filter="Wave audio (*.wav)|*.wav",FileName=Path.GetFileName(destination.Text)};if(d.ShowDialog()==true)destination.Text=d.FileName;};
        var options=new WrapPanel();options.Children.Add(new TextBlock{Text="44.1 kHz",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)});
        depth=new ComboBox{ItemsSource=new[]{"16-bit PCM","32-bit float"},SelectedIndex=0};options.Children.Add(depth);channels=new ComboBox{ItemsSource=new[]{"Stereo","Mono"},SelectedIndex=0};options.Children.Add(channels);panel.Children.Add(options);
        var tailRow=new WrapPanel();tailRow.Children.Add(new TextBlock{Text="Release tail (seconds)",VerticalAlignment=VerticalAlignment.Center});release=new Slider{Minimum=0,Maximum=8,Value=2,Width=160,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,AutoToolTipPrecision=1};tailRow.Children.Add(release);panel.Children.Add(tailRow);
        overrides=new CheckBox{Content="Include current manual overrides",IsChecked=true};mutes=new CheckBox{Content="Respect muted channels",IsChecked=true};tempo=new CheckBox{Content="Use current tempo multiplier",IsChecked=true};panel.Children.Add(overrides);panel.Children.Add(mutes);panel.Children.Add(tempo);
        progress=new ProgressBar{Minimum=0,Maximum=100,Height=11,Margin=new Thickness(4,9,4,2)};panel.Children.Add(progress);
        info=new TextBlock{Text="Offline software synthesis; no speaker or sound-card device required.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,0,7)};panel.Children.Add(info);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};start=new Button{Content="Export WAV",IsDefault=true};cancel=new Button{Content="Close"};buttons.Children.Add(start);buttons.Children.Add(cancel);panel.Children.Add(buttons);
        start.Click+=async(_,_)=>await Run();cancel.Click+=(_,_)=>{if(cancellation!=null)cancellation.Cancel();else Close();};
        Closing+=(_,e)=>{if(cancellation!=null){cancellation.Cancel();e.Cancel=true;}};
    }
    async Task Run()
    {
        string path;try{path=Path.GetFullPath(destination.Text);}catch(Exception e){info.Text=e.Message;return;}
        if(File.Exists(path)&&MessageBox.Show(this,"Replace the existing WAV file?","WAV export",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        var outChannels=channels.SelectedIndex==0?2:1;bool floating=depth.SelectedIndex==1;
        var opts=source.Options with{Polyphony=128,SectionLoop=false,GlobalLoop=false};var locks=source.Overrides();var current=source.Snapshot();var useLocks=overrides.IsChecked==true;var useMute=mutes.IsChecked==true;var speed=tempo.IsChecked==true?source.Speed:1.0;var gain=source.Gain;double tail=release.Value;
        var cts=new CancellationTokenSource();cancellation=cts;start.IsEnabled=false;cancel.Content="Cancel";progress.Value=0;
        string tmp=path+".partial-"+Guid.NewGuid().ToString("N");
        try{
            var report=new Progress<double>(p=>{progress.Value=p;info.Text=$"Rendering… {p:F1}%";});
            await Task.Run(()=>{
                var synth=new Synth{Options=opts,Gain=gain,Speed=speed,Loop=false};synth.Load(song);
                for(int i=0;i<16;i++){if(useLocks)synth.SetOverride(i,locks[i]);if(useMute&&current[i].Muted)synth.Mute(i,true);}synth.Play();
                long remaining=(long)Math.Ceiling((song.Duration/speed+tail)*Synth.Rate);long total=remaining;
                long bytes=remaining*outChannels*(floating?4:2);if(bytes>uint.MaxValue-128)throw new InvalidOperationException("WAV would exceed the RIFF size limit.");
                var format=floating?WaveFormat.CreateIeeeFloatWaveFormat(Synth.Rate,outChannels):new WaveFormat(Synth.Rate,16,outChannels);
                using(var writer=new WaveFileWriter(tmp,format)){
                    var buffer=new float[2048];var pcm=new byte[2048*4];long blocks=0;
                    while(remaining>0){cts.Token.ThrowIfCancellationRequested();int frames=(int)Math.Min(1024,remaining);synth.Read(buffer,0,frames*2);int off=0;
                        void Write(float sample){if(floating){var b=BitConverter.GetBytes(sample);Buffer.BlockCopy(b,0,pcm,off,4);off+=4;}else{short v=(short)Math.Clamp(Math.Round(sample*32767),short.MinValue,short.MaxValue);pcm[off++]=(byte)v;pcm[off++]=(byte)(v>>8);}}
                        for(int i=0;i<frames;i++){if(outChannels==1)Write((buffer[i*2]+buffer[i*2+1])/2);else{Write(buffer[i*2]);Write(buffer[i*2+1]);}}
                        writer.Write(pcm,0,off);remaining-=frames;if(++blocks%16==0) ((IProgress<double>)report).Report((total-remaining)*100.0/Math.Max(1,total));
                    }
                }
                cts.Token.ThrowIfCancellationRequested();File.Move(tmp,path,true);
            });
            progress.Value=100;info.Text="WAV exported: "+path;
        }catch(OperationCanceledException){info.Text="Export cancelled; destination left unchanged.";}catch(Exception e){info.Text=e.Message;}
        finally{if(File.Exists(tmp))try{File.Delete(tmp);}catch{} cancellation=null;cts.Dispose();start.IsEnabled=true;cancel.Content="Close";}
    }
}
