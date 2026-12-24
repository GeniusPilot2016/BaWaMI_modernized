using System.IO;
using System.Buffers.Binary;
namespace Bawami.Engine;
public readonly record struct MidiMessage(double Time,int Status,int A,int B,byte[]? Data=null);
public sealed record MidiSong(string Name,List<MidiMessage> Messages,double Duration)
{
    sealed record Raw(long Tick,int Status,int A,int B,byte[]? Data);
    // MIDI numbers of the variable-length variety can occupy up to four bytes.
    static int ReadVar(BinaryReader r,long end)
    {
        int v=0;for(int i=0;i<4;i++){if(r.BaseStream.Position>=end)throw new InvalidDataException("Truncated MIDI event.");int b=r.ReadByte();v=(v<<7)|(b&127);if(b<128)return v;}throw new InvalidDataException("Invalid MIDI variable-length number.");
    }
    static byte[] ReadBytes(BinaryReader r,int count,long end){if(count<0||r.BaseStream.Position+count>end)throw new InvalidDataException("Truncated MIDI chunk.");var b=r.ReadBytes(count);if(b.Length!=count)throw new EndOfStreamException();return b;}
    static int U16(BinaryReader r)=>BinaryPrimitives.ReadUInt16BigEndian(r.ReadBytes(2));
    static uint U32(BinaryReader r)=>BinaryPrimitives.ReadUInt32BigEndian(r.ReadBytes(4));
    static string Tag(BinaryReader r)=>System.Text.Encoding.ASCII.GetString(r.ReadBytes(4));
    static int TrackByte(BinaryReader r,long end)
    {
        if(r.BaseStream.Position>=end)throw new InvalidDataException("Truncated MIDI event.");
        return r.ReadByte();
    }
    // Keep the checking here too (even if the file has a very innocent-looking name).
    public static MidiSong Load(string path,bool strict=true,CancellationToken cancellation=default)
    {
        return ReadStream(File.OpenRead(path),path,strict,cancellation);
    }

    // The reader owns the stream for both disk files and generated MIDI.
    internal static MidiSong ReadStream(Stream stream,string path,bool strict,CancellationToken cancellation)
    {
        using var r=new BinaryReader(stream);
        if(r.BaseStream.Length>(strict?64L:128L)*1024*1024)throw new InvalidDataException("MIDI file exceeds the size limit.");
        if(r.BaseStream.Length<14||Tag(r)!="MThd")throw new InvalidDataException("Not a Standard MIDI File.");
        uint header=U32(r);if(header<6||header>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException("Invalid MIDI header.");
        int format=U16(r),tracks=U16(r),division=U16(r);
        if(tracks>(strict?1024:4096)||format==0&&tracks!=1)throw new InvalidDataException("Invalid MIDI track count.");
        if(format>1||tracks<1)throw new NotSupportedException("MIDI format 0 or 1 is required.");
        if((division&0x8000)!=0||division==0)throw new NotSupportedException("SMPTE timing is not supported.");
        r.BaseStream.Position+=header-6;
        var all=new List<Raw>();long last=0;
        for(int t=0;t<tracks;t++){
            if(r.BaseStream.Length-r.BaseStream.Position<8||Tag(r)!="MTrk")throw new InvalidDataException("Expected MTrk.");
            uint len=U32(r);long end=r.BaseStream.Position+len;if(end>r.BaseStream.Length)throw new InvalidDataException("Truncated MIDI track.");
            byte[] Payload(int n){
                if(n>(strict?1:4)*1024*1024)throw new InvalidDataException("MIDI payload exceeds the size limit.");
                return ReadBytes(r,n,end);
            }
            long tick=0;int running=0;bool ended=false;
            while(r.BaseStream.Position<end){
                if((all.Count&4095)==0)cancellation.ThrowIfCancellationRequested();
                if(all.Count>=(strict?1000000:2000000))throw new InvalidDataException("Too many MIDI events.");
                tick+=ReadVar(r,end);last=Math.Max(tick,last);int status=TrackByte(r,end);int first=-1;
                if(status<128){if(running==0)throw new InvalidDataException("Missing running status.");first=status;status=running;}
                if(status==0xff){running=0;int kind=TrackByte(r,end);int n=ReadVar(r,end);var bytes=Payload(n);
                    if(kind>127||kind==0x2f&&n!=0||kind==0x51&&(n!=3||(bytes[0]|bytes[1]|bytes[2])==0))
                        throw new InvalidDataException("Invalid MIDI meta event.");
                    all.Add(new(tick,status,kind,0,bytes));if(kind==0x2f){ended=true;break;}}
                else if(status==0xf0||status==0xf7){running=0;int n=ReadVar(r,end);all.Add(new(tick,status,0,0,Payload(n)));}
                else if(status>=0x80&&status<=0xef){
                    running=status;int a=first>=0?first:TrackByte(r,end),b=(status&0xe0)==0xc0?0:TrackByte(r,end);if(a>127||b>127)throw new InvalidDataException("Invalid MIDI channel data.");all.Add(new(tick,status,a,b,null));
                }else throw new InvalidDataException($"Unsupported MIDI status {status:X2}.");
                if(r.BaseStream.Position>end)throw new InvalidDataException("MIDI event exceeds its track.");
            }
            if(strict&&(!ended||r.BaseStream.Position!=end))
                throw new InvalidDataException("Missing or misplaced end-of-track event.");
            r.BaseStream.Position=end;
        }
        cancellation.ThrowIfCancellationRequested();
        var list=new List<MidiMessage>(all.Count);double tempo=500000,time=0;long before=0;
        // Now that the tracks are together, turn MIDI ticks into seconds using each intervening tempo.
        foreach(var e in all.OrderBy(x=>x.Tick)){
            time+=(e.Tick-before)*tempo/(division*1e6);before=e.Tick;
            if((list.Count&4095)==0)cancellation.ThrowIfCancellationRequested();
            if(time>(strict?24:72)*3600)throw new InvalidDataException("MIDI duration exceeds the limit.");
            list.Add(new(time,e.Status,e.A,e.B,e.Data));
            if(e.Status==0xff&&e.A==0x51&&e.Data?.Length==3){int nextTempo=(e.Data[0]<<16)|(e.Data[1]<<8)|e.Data[2];if(nextTempo>0)tempo=nextTempo;}
        }
        time+=(last-before)*tempo/(division*1e6);
        return new(Path.GetFileName(path),list,time);
    }
}
