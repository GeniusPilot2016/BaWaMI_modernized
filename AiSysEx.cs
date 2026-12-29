using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Bawami;

internal static class AiSysEx
{
    internal sealed record Cue(int Tick,string Kind,byte[] Payload);

    // Roland DT1: device 10h, model, command, address, data, checksum, EOX.
    // The longest supported packet is 73 bytes, allowing a one-byte SMF length.
    static byte[] Packet(byte model,byte a,byte b,byte c,byte[] data)
    {
        var bytes=new byte[9+data.Length];
        bytes[0]=0x41; bytes[1]=0x10; bytes[2]=model; bytes[3]=0x12;
        bytes[4]=a; bytes[5]=b; bytes[6]=c;
        data.CopyTo(bytes,7);
        int sum=a+b+c;
        foreach(byte value in data)sum+=value;
        bytes[^2]=(byte)((-sum)&127);
        bytes[^1]=0xf7;
        return bytes;
    }

    static JsonElement Get(JsonElement obj,string key)
    {
        if(obj.ValueKind==JsonValueKind.Object)
            foreach(var p in obj.EnumerateObject())
                if(string.Equals(p.Name,key,StringComparison.OrdinalIgnoreCase))return p.Value;
        return default;
    }

    static int Integer(JsonElement item,string field)
    {
        var v=Get(item,field);
        return (v.ValueKind is JsonValueKind.String or JsonValueKind.Number) &&
            int.TryParse(v.ToString(),out int number) ? number : -1;
    }

    static byte[]? Encode(JsonElement item,string kind,bool zeroBasedChannels)
    {
        if(kind=="text")
        {
            var text=Get(item,"text");
            if(text.ValueKind!=JsonValueKind.String)return null;
            string label=text.GetString()!.Trim();
            if(label.Length is <1 or >32 || label.Any(c=>c<32||c>126))return null;
            return Packet(0x45,0x10,0,0,Encoding.ASCII.GetBytes(label));
        }
        if(kind=="bitmap")
        {
            var rows=Get(item,"rows");
            if(rows.ValueKind!=JsonValueKind.Array || rows.GetArrayLength()!=16)return null;
            byte[] pixels=new byte[64];
            for(int y=0;y<16;y++)
            {
                if(rows[y].ValueKind!=JsonValueKind.String)return null;
                string row=rows[y].GetString()!;
                if(row.Length!=16)return null;
                for(int x=0;x<16;x++)
                {
                    if(row[x]=='1')pixels[x/5*16+y]|=(byte)(1<<(4-x%5));
                    else if(row[x]!='0')return null;
                }
            }
            return Packet(0x45,0x10,1,0,pixels);
        }
        int address=kind switch { "reverb"=>0x22,"chorus"=>0x21,"pan"=>0x1c,_=>-1 };
        int channel=Integer(item,"channel"), value=Integer(item,"value");
        if(zeroBasedChannels && channel is >=0 and <=15)channel++;
        if(address<0 || channel is <1 or >16 || value is <0 or >127 || (kind=="pan" && value==0))return null;
        // GS part 0 maps to MIDI channel 10. Parts 1..9 map to channels 1..9.
        int part=channel==10?0:channel<10?channel:channel-1;
        return Packet(0x42,0x40,(byte)(0x10|part),(byte)address,new[]{(byte)value});
    }

    internal static List<Cue> Read(JsonElement root,int[] starts,int lastTick,bool zeroBasedChannels=false)
    {
        var cues=new List<Cue>();
        var items=Get(root,"sysex");
        if(items.ValueKind==JsonValueKind.Array)
        {
            int limit=Math.Min(items.GetArrayLength(),32);
            for(int i=0;i<limit;i++)
            {
                var item=items[i];
                int section=Integer(item,"section");
                var type=Get(item,"type");
                string kind=type.ValueKind==JsonValueKind.String ? type.GetString()!.Trim().ToLowerInvariant() : "";
                var payload=Encode(item,kind,zeroBasedChannels);
                if(payload==null || section<0 || section>=starts.Length || starts[section]>=lastTick)
                {
                    Debug.WriteLine($"[AI] Skipped invalid SysEx event {i}");
                    continue;
                }
                cues.Add(new Cue(starts[section],kind,payload));
            }
        }
        return cues.OrderBy(c=>c.Tick).ToList();
    }
}
