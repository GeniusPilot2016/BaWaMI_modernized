using System.IO;
using System.Buffers.Binary;
namespace Bawami.Engine;
public readonly record struct MidiMessage(double Time,int Status,int A,int B,byte[]? Data=null);
public sealed record MidiSong(string Name,List<MidiMessage> Messages,double Duration)
{
    sealed record Raw(long Tick,int Status,int A,int B,byte[]? Data);
    static int ReadVar(BinaryReader r,long end)
    {
        int v=0;for(int i=0;i<4;i++){if(r.BaseStream.Position>=end)throw new InvalidDataException("Truncated MIDI event.");int b=r.ReadByte();v=(v<<7)|(b&127);if(b<128)return v;}throw new InvalidDataException("Invalid MIDI variable-length number.");
    }
    static byte[] ReadBytes(BinaryReader r,int count,long end){if(count<0||r.BaseStream.Position+count>end)throw new InvalidDataException("Truncated MIDI chunk.");var b=r.ReadBytes(count);if(b.Length!=count)throw new EndOfStreamException();return b;}
    static int U16(BinaryReader r)=>BinaryPrimitives.ReadUInt16BigEndian(r.ReadBytes(2));
    static uint U32(BinaryReader r)=>BinaryPrimitives.ReadUInt32BigEndian(r.ReadBytes(4));
    static string Tag(BinaryReader r)=>System.Text.Encoding.ASCII.GetString(r.ReadBytes(4));
    public static MidiSong Load(string path)
    {
        using var r=new BinaryReader(File.OpenRead(path));
        if(Tag(r)!="MThd")throw new InvalidDataException("Not a Standard MIDI File.");
        uint header=U32(r);if(header<6||header>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException("Invalid MIDI header.");
        int format=U16(r),tracks=U16(r),division=U16(r);
        if(format>1||tracks<1)throw new NotSupportedException("MIDI format 0 or 1 is required.");
        if((division&0x8000)!=0||division==0)throw new NotSupportedException("SMPTE timing is not supported.");
        r.BaseStream.Position+=header-6;
        var all=new List<Raw>();long last=0;
        for(int t=0;t<tracks;t++){
            if(Tag(r)!="MTrk")throw new InvalidDataException("Expected MTrk.");
            uint len=U32(r);long end=r.BaseStream.Position+len;if(end>r.BaseStream.Length)throw new InvalidDataException("Truncated MIDI track.");
            long tick=0;int running=0;
            while(r.BaseStream.Position<end){
                tick+=ReadVar(r,end);last=Math.Max(tick,last);int status=r.ReadByte();int first=-1;
                if(status<128){if(running==0)throw new InvalidDataException("Missing running status.");first=status;status=running;}
                if(status==0xff){running=0;int kind=r.ReadByte();int n=ReadVar(r,end);var bytes=ReadBytes(r,n,end);all.Add(new(tick,status,kind,0,bytes));if(kind==0x2f)break;}
                else if(status==0xf0||status==0xf7){running=0;int n=ReadVar(r,end);all.Add(new(tick,status,0,0,ReadBytes(r,n,end)));}
                else if(status>=0x80&&status<=0xef){
                    running=status;int a=first>=0?first:r.ReadByte(),b=(status&0xe0)==0xc0?0:r.ReadByte();if(a>127||b>127)throw new InvalidDataException("Invalid MIDI channel data.");all.Add(new(tick,status,a,b,null));
                }else throw new InvalidDataException($"Unsupported MIDI status {status:X2}.");
                if(r.BaseStream.Position>end)throw new InvalidDataException("MIDI event exceeds its track.");
            }
            r.BaseStream.Position=end;
        }
        var list=new List<MidiMessage>();double tempo=500000,time=0;long before=0;
        foreach(var e in all.OrderBy(x=>x.Tick)){
            time+=(e.Tick-before)*tempo/(division*1e6);before=e.Tick;
            list.Add(new(time,e.Status,e.A,e.B,e.Data));
            if(e.Status==0xff&&e.A==0x51&&e.Data?.Length==3){int nextTempo=(e.Data[0]<<16)|(e.Data[1]<<8)|e.Data[2];if(nextTempo>0)tempo=nextTempo;}
        }
        time+=(last-before)*tempo/(division*1e6);
        return new(Path.GetFileName(path),list,time);
    }
}
