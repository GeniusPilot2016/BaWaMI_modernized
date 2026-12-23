using System.Diagnostics;
using System.IO;
using NAudio.Wave;

namespace Bawami.Engine;

internal static class AudioExport
{
    // The MIDI can run as fast as the CPU will let it when writing to a file.
    // Use a separate synth so the player need not go on an unexpected holiday.
    public static async Task Render(MidiSong song,Synth source,string path,int? quality,
        IProgress<double>? report,CancellationToken token,int channels=2,bool floating=false,
        bool useLocks=true,bool useMute=true,double speed=1,double tail=2)
    {
        var options=source.Options with{Polyphony=128,SectionLoop=false,GlobalLoop=false};
        var locks=source.Overrides();
        var current=source.Snapshot(false);
        double gain=source.Gain;
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid().ToString("N"));
        string wav=temp+".wav",ogg=temp+".ogg";
        try{
            await Task.Run(()=>{
                var synth=new Synth{Options=options,Gain=gain,Speed=speed,Loop=false};
                synth.Load(song);
                for(int i=0;i<16;i++){
                    if(useLocks)synth.SetOverride(i,locks[i]);
                    if(useMute&&current[i].Muted)synth.Mute(i,true);
                }
                synth.Play();
                double framesRequired=Math.Ceiling((song.Duration/speed+tail)*Synth.Rate);
                if(!double.IsFinite(framesRequired)||framesRequired<0||framesRequired>uint.MaxValue||channels is not (1 or 2))
                    throw new InvalidOperationException("Invalid export length or channel count.");
                long total=(long)framesRequired;
                if(total*channels*(floating?4:2)>uint.MaxValue-128)
                    throw new InvalidOperationException("WAV would exceed the RIFF size limit.");
                var format=floating?WaveFormat.CreateIeeeFloatWaveFormat(Synth.Rate,channels):new WaveFormat(Synth.Rate,16,channels);
                using var writer=new WaveFileWriter(wav,format);
                var buffer=new float[2048];
                var pcm=new byte[8192];
                for(long done=0;done<total;){
                    token.ThrowIfCancellationRequested();
                    int frames=(int)Math.Min(1024,total-done);
                    synth.Read(buffer,0,frames*2);
                    int offset=0;
                    for(int i=0;i<frames*channels;i++){
                        float sample=channels==1?(buffer[2*i]+buffer[2*i+1])/2:buffer[i];
                        if(floating){
                            BitConverter.TryWriteBytes(pcm.AsSpan(offset),sample);
                            offset+=4;
                        }else{
                            short v=options.Mix8Bit?(short)(sample*32768):
                                (short)Math.Clamp(Math.Round(sample*32767),short.MinValue,short.MaxValue);
                            pcm[offset++]=(byte)v;
                            pcm[offset++]=(byte)(v>>8);
                        }
                    }
                    writer.Write(pcm,0,offset);
                    done+=frames;
                    if(done%16384==0)report?.Report(done*(quality.HasValue?90d:100d)/total);
                }
            },token);
            token.ThrowIfCancellationRequested();
            if(quality is int q){
                string dir=Path.Combine(AppContext.BaseDirectory,"Data","tools");
                var start=new ProcessStartInfo(Path.Combine(dir,"oggenc.exe")){
                    WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                    ArgumentList={"-Q","-q",q.ToString(System.Globalization.CultureInfo.InvariantCulture),"-o",ogg,wav}
                };
                using var encoder=Process.Start(start)??throw new IOException("Could not start oggenc.");
                try{await encoder.WaitForExitAsync(token);}
                catch(OperationCanceledException){
                    if(!encoder.HasExited)encoder.Kill();
                    await encoder.WaitForExitAsync();
                    throw;
                }
                if(encoder.ExitCode!=0||!File.Exists(ogg)||new FileInfo(ogg).Length==0)
                    throw new IOException($"OGG encoding failed ({encoder.ExitCode}).");
            }
            token.ThrowIfCancellationRequested();
            // Only replace the destination once the whole file is ready. A half-song is of rather little use.
            File.Move(quality.HasValue?ogg:wav,path,true);
            report?.Report(100);
        }finally{
            foreach(string f in new[]{wav,ogg})try{File.Delete(f);}catch(IOException){}
        }
    }
}
