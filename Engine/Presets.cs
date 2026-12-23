using System.IO;
using System.Globalization;
namespace Bawami.Engine;
public sealed class Presets
{
    readonly string root=Path.Combine(AppContext.BaseDirectory,"Data");
    readonly Dictionary<(int,int,int),Dictionary<string,double>> cache=new();
    Dictionary<string,double> defaults;
    readonly Dictionary<int,string> names=new();
    readonly Dictionary<(int,int,int),string> variantNames=new();
    InstrumentChoice[] choices=Array.Empty<InstrumentChoice>();
    readonly Dictionary<int,(int note,InstrumentChoice? tone)> drumMaps=new();
    readonly string editsFolder;
    readonly Dictionary<(int,int,int),Dictionary<string,double>> originals = new();
    public Presets() : this(InstrumentEdits.Folder) { }
    internal Presets(string folder)
    {
        editsFolder=folder;
        defaults=new();
        Reload();
    }

    internal Dictionary<string,double> Original(InstrumentChoice choice) =>
        new(originals[(choice.Program,choice.Msb,choice.Lsb)],StringComparer.OrdinalIgnoreCase);

    // Apply user values only after all bank variants have inherited their factory program.
    // Begin with the original values; a handful of edits should not erase the rest of the instrument.
    internal void ApplyEdits(InstrumentChoice choice, IReadOnlyDictionary<string,double> edits)
    {
        var values=Original(choice);
        foreach(var pair in edits)
            if(values.ContainsKey(pair.Key) && InstrumentEdits.IsValid(pair.Key,pair.Value))
                values[pair.Key]=pair.Value;
        cache[(choice.Program,choice.Msb,choice.Lsb)]=values;
    }
    static Dictionary<string,double> Read(string file)
    {
        var result=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(file)||new FileInfo(file).Length>262144)return result;
        foreach(var line in File.ReadLines(file)){
            var content=line.Split("//",2,StringSplitOptions.None)[0].Trim();
            var p=content.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(p.Length>=2 && double.TryParse(p[1],NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&InstrumentEdits.IsValid(p[0],v))result[p[0]]=v;
        }
        return result;
    }
    public Dictionary<string,double> Get(int program,int msb,int lsb)
        =>cache.TryGetValue((program,msb,lsb),out var variant)?variant:cache.TryGetValue((program,0,0),out var standard)?standard:defaults;

    public (int note,InstrumentChoice? tone) DrumMap(int note)=>!SpeakerPercussion.Supported(note)&&drumMaps.TryGetValue(note,out var map)?map:(note,null);
    (int note,InstrumentChoice? tone) LoadDrumMap(int note)
    {
        if(drumMaps.TryGetValue(note,out var map))return map;
        var file=Path.Combine(root,"percmap",$"{note:D3}.txt");
        if(File.Exists(file)&&new FileInfo(file).Length<=262144)foreach(var line in File.ReadLines(file)){
            var p=line.Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(p.Length>=2&&p[0].Equals("REMAP",StringComparison.OrdinalIgnoreCase)&&int.TryParse(p[1],out var dest))return drumMaps[note]=(Math.Clamp(dest,0,127),null);
            if(p.Length>=3&&p[0].Equals("TONE",StringComparison.OrdinalIgnoreCase)&&int.TryParse(p[2],out var pitch)){
                var components=p[1].Split('_');if(!int.TryParse(components[0],out var program))continue;
                int msb=components.Length>1&&int.TryParse(components[1],out var m)?m:0,lsb=components.Length>2&&int.TryParse(components[2],out var l)?l:0;
                if((uint)program>127||(uint)msb>127||(uint)lsb>127)continue;
                return drumMaps[note]=(Math.Clamp(pitch,0,127),new InstrumentChoice(program,msb,lsb,Name(program,msb,lsb)));
            }
        }
        return drumMaps[note]=(note,null);
    }
    // Never open instrument or name files from the real-time output thread.
    // Do the disk reading up front. Hard drives have no obligation to finish in time for the next sample.
    public void Reload()
    {
        cache.Clear();names.Clear();variantNames.Clear();drumMaps.Clear();
        defaults=Read(Path.Combine(root,"inst","default.txt"));
        var list=new List<InstrumentChoice>();
        for(int i=0;i<128;i++){
            var values=new Dictionary<string,double>(defaults,StringComparer.OrdinalIgnoreCase);
            foreach(var kv in Read(Path.Combine(root,"inst",$"{i:D3}.txt")))values[kv.Key]=kv.Value;
            cache[(i,0,0)]=values;
            var path=Path.Combine(root,"instname",$"{i:D3}.txt");
            names[i]=File.Exists(path)?File.ReadLines(path).FirstOrDefault()?.Trim()??$"Program {i+1}":$"Program {i+1}";
            list.Add(new(i,0,0,names[i]));
        }
        foreach(var file in Directory.EnumerateFiles(Path.Combine(root,"inst"),"*_*.txt")){
            string id=Path.GetFileNameWithoutExtension(file);string[] parts=id.Split('_');
            if(parts.Length!=3||!int.TryParse(parts[0],out int p)||!int.TryParse(parts[1],out int m)||!int.TryParse(parts[2],out int l)||(uint)p>127||(uint)m>127||(uint)l>127)continue;
            var values=new Dictionary<string,double>(cache[(p,0,0)],StringComparer.OrdinalIgnoreCase);
            foreach(var kv in Read(file))values[kv.Key]=kv.Value;
            cache[(p,m,l)]=values;
            string label=Path.Combine(root,"instname",id+".txt");
            string name=File.Exists(label)?File.ReadLines(label).FirstOrDefault()?.Trim()??Name(p):Name(p);
            variantNames[(p,m,l)]=name;
            if(m!=0||l!=0)list.Add(new(p,m,l,name));
        }
        choices=list.OrderBy(x=>x.Program).ThenBy(x=>x.Msb).ThenBy(x=>x.Lsb).ToArray();
        originals.Clear();
        foreach(var entry in cache) originals[entry.Key]=entry.Value;
        if(Directory.Exists(editsFolder))
            foreach(var choice in choices)
            {
                string file=InstrumentEdits.FileName(editsFolder,choice);
                if(!File.Exists(file))continue;
                try { ApplyEdits(choice,Read(file)); }
                catch(IOException) { /* An unavailable user preset must not block playback. */ }
                catch(UnauthorizedAccessException) { }
            }
        for(int i=0;i<128;i++)LoadDrumMap(i);
    }
    public IReadOnlyList<InstrumentChoice> Choices()=>choices;
    public string Name(int program,int msb,int lsb)=>variantNames.TryGetValue((program,msb,lsb),out var label)?label:Name(program);
    public string Name(int program)=>names.TryGetValue(program,out var label)?label:$"Program {program+1}";
}
