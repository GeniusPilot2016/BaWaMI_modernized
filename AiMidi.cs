using System.IO;
using System.Text.Json;

namespace Bawami;

// Transcode only events supplied by the selected model. SysEx is encoded from named operations only.
internal static class AiMidi
{
    static Result Bad(string field)
    {
        System.Diagnostics.Debug.WriteLine($"[AI] Invalid arrangement at {field}");
        return new Result(null,Localization.T("Invalid arrangement field")+" · "+field);
    }

    static JsonElement Field(JsonElement obj,string name)
    {
        if(obj.ValueKind==JsonValueKind.Object)
            foreach(var p in obj.EnumerateObject())
                if(string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase))return p.Value;
        return default;
    }

    // All fields in this format are nonnegative. Never coerce a missing value to zero.
    static int Number(JsonElement item)
    {
        if(item.ValueKind==JsonValueKind.Number && item.TryGetInt32(out int integer))return integer;
        if((item.ValueKind is JsonValueKind.Number or JsonValueKind.String) &&
            decimal.TryParse(item.ToString(),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out var value) &&
            value==decimal.Truncate(value) && value>=0 && value<=int.MaxValue)return (int)value;
        return -1;
    }

    static int Size(JsonElement item) =>
        item.ValueKind==JsonValueKind.Array ? item.GetArrayLength() : -1;

    static int[] Programs(JsonElement source)
    {
        var patches=Enumerable.Repeat(-1,16).ToArray();
        void Read(int slot,JsonElement item)
        {
            if(item.ValueKind==JsonValueKind.Object)item=Field(item,"program");
            int patch=Number(item);
            if(patch is >=0 and <=127)patches[slot]=patch;
            else System.Diagnostics.Debug.WriteLine($"[AI] programs[{slot}] omitted, keeping default for channel {slot+1}");
        }
        // Preserve array positions even for empty or nonnumeric percussion slots.
        if(source.ValueKind==JsonValueKind.Array)
        {
            for(int i=0;i<Math.Min(16,source.GetArrayLength());i++)Read(i,source[i]);
        }
        else if(source.ValueKind==JsonValueKind.Object)
        {
            int first=source.TryGetProperty("0",out _)?0:1;
            foreach(var p in source.EnumerateObject())
                if(int.TryParse(p.Name,out int channel) && channel>=first && channel<first+16)
                    Read(channel-first,p.Value);
        }
        return patches;
    }

    internal sealed record Result(byte[]? Midi, string? Error = null, string? Title = null, string? FileName = null);

    internal static Result Convert(string text)
    {
        // Accept Markdown fences and introductory prose around one complete object.
        int first=text.IndexOf('{'), last=text.LastIndexOf('}');
        if(first<0 || last<=first)return new Result(null,Localization.T("No complete JSON object returned."));
        using var doc=JsonDocument.Parse(text.AsMemory(first,last-first+1),new JsonDocumentOptions
            { MaxDepth=16, AllowTrailingCommas=true, CommentHandling=JsonCommentHandling.Skip });
        var root=doc.RootElement;
        // A declined request is a valid provider reply. Let the UI present it.
        string? ResponseText(string name)
        {
            foreach (var property in root.EnumerateObject())
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString()?.Trim();
            return null;
        }
        string? message = ResponseText("errorMessage");
        if (!string.IsNullOrWhiteSpace(message))
            return new Result(null, message, ResponseText("title"));

        var programs=Programs(Field(root,"programs"));
        int bpm=Number(Field(root,"bpm"));
        if(bpm is <30 or >300)return Bad("bpm");
        var patterns=Field(root,"patterns");
        var order=Field(root,"order");
        int patternCount=Size(patterns), sections=Size(order);
        if(patternCount is <1 or >64)return Bad("patterns");
        if(sections is <1 or >512)return Bad("order");
        System.Diagnostics.Debug.WriteLine($"[AI] BPM={bpm} patterns={patternCount} sections={sections}");
        const int ticksPerStep=60;
        // The target is only a prompt preference. Keep absolute MIDI ticks in range.
        const int maxSteps=int.MaxValue/ticksPerStep;
        var events=new List<(int Tick,int Status,int Pitch,int Velocity)>();
        var sectionTicks=new int[sections];
        var reportedInvalidNotes=new HashSet<string>(StringComparer.Ordinal);
        // Some text models number MIDI channels from zero despite the prompt's
        // one-based wording. Detect that convention across the complete score,
        // then shift every channel together so channel relationships are kept.
        bool zeroBasedChannels=false;
        for(int p=0;p<patternCount && !zeroBasedChannels;p++)
        {
            var candidateNotes=Field(patterns[p],"notes");
            for(int n=0;n<Size(candidateNotes);n++)
                if(Size(candidateNotes[n])==5 && Number(candidateNotes[n][2])==0)
                { zeroBasedChannels=true; break; }
        }
        if(zeroBasedChannels)
            System.Diagnostics.Debug.WriteLine("[AI] Detected zero-based MIDI channels; converting 0..15 to 1..16");
        int offset=0,section=0;
        foreach(var reference in order.EnumerateArray())
        {
            sectionTicks[section]=offset*ticksPerStep;
            string orderPath=$"order[{section++}]";
            int index=Number(reference);
            if(index<0 || index>=patternCount) return Bad(orderPath);
            string path=$"patterns[{index}].";
            var pattern=patterns[index];
            int steps=Number(Field(pattern,"steps"));
            var notes=Field(pattern,"notes");
            if(steps<1 || steps>maxSteps-offset)return Bad(path+"steps");
            int count=Size(notes);
            if(count is <0 or >2048)return Bad(path+"notes");

            if(events.Count+2*count>131072)return Bad("notes > 65536");
            for(int i=0;i<count;i++)
            {
                var note=notes[i];
                string at=$"{path}notes[{i}]";
                if(Size(note)!=5)
                {
                    if(reportedInvalidNotes.Add(at))
                        System.Diagnostics.Debug.WriteLine($"[AI] Skipping malformed note at {at}: expected 5 values, got {Size(note)}");
                    continue;
                }
                int start=Number(note[0]),length=Number(note[1]),channel=Number(note[2]);
                int pitch=Number(note[3]),velocity=Number(note[4]);
                if(zeroBasedChannels && channel is >=0 and <=15)channel++;
                if(start<0 || start>=steps || length<1 || length>maxSteps-offset-start ||
                    channel is <1 or >16 || pitch is <0 or >127 || velocity is <1 or >127)
                {
                    if(reportedInvalidNotes.Add(at))
                        System.Diagnostics.Debug.WriteLine($"[AI] Skipping out-of-range note at {at}: start={start}, length={length}, steps={steps}, channel={channel}, pitch={pitch}, velocity={velocity}");
                    continue;
                }
                int tick=(offset+start)*ticksPerStep;
                events.Add((tick,0x90+channel-1,pitch,velocity));
                events.Add((tick+length*ticksPerStep,0x80+channel-1,pitch,0));
            }
            offset+=steps;
        }
        if(events.Count==0)return Bad("notes");
        events.Sort();
        System.Diagnostics.Debug.WriteLine($"[AI] {events.Count/2} notes, last release tick={events[^1].Tick}");
        using var track = new MemoryStream();
        void Emit(params byte[] bytes) => track.Write(bytes);
        int tempo = 60000000 / bpm;
        Emit(0,0xff,0x51,3,(byte)(tempo>>16),(byte)(tempo>>8),(byte)tempo);
        for(int i=0;i<programs.Length;i++)
            if(programs[i]>=0)Emit(0,(byte)(0xc0+i),(byte)programs[i]);
        // A same-key retrigger supersedes the earlier release. Track the
        // number of outstanding releases and send only the final Note Off.
        var active = new int[16,128];
        var system = AiSysEx.Read(root,sectionTicks,events[^1].Tick,zeroBasedChannels);
        int previous=0, nextSystem=0;
        bool invalidDelta=false;
        foreach(var e in events)
        {
            while(nextSystem<system.Count && system[nextSystem].Tick<=e.Tick)
            {
                var cue=system[nextSystem++];
                WriteDelta(cue.Tick);
                // SMF F0 lengths count the terminating F7 but exclude the opening F0.
                Emit(0xf0,(byte)cue.Payload.Length);
                track.Write(cue.Payload);
                System.Diagnostics.Debug.WriteLine($"[AI arranged] tick={cue.Tick} SysEx {cue.Kind} bytes={cue.Payload.Length}");
            }
            ref int held=ref active[e.Status&15,e.Pitch];
            if(e.Velocity>0)
            {
                if(held++>0) EmitDelta(e.Tick, (byte)(0x80|(e.Status&15)),(byte)e.Pitch,0);
            }
            else if(--held>0) continue;
            EmitDelta(e.Tick,(byte)e.Status,(byte)e.Pitch,(byte)e.Velocity);
        }
        void EmitDelta(int tick,byte status,byte pitch,byte velocity)
        {
            WriteDelta(tick);
            Emit(status,pitch,velocity);
        }
        void WriteDelta(int tick)
        {
            int delta=tick-previous;
            // MIDI delta times are variable-length integers of up to four bytes.
            if ((uint)delta > 0x0fffffff) { invalidDelta=true; return; }
            if (delta >= 1 << 21) track.WriteByte((byte)(128 | (delta >> 21)));
            if (delta >= 1 << 14) track.WriteByte((byte)(128 | ((delta >> 14) & 127)));
            if (delta >= 1 << 7) track.WriteByte((byte)(128 | ((delta >> 7) & 127)));
            track.WriteByte((byte)(delta & 127));
            previous=tick;
        }
        if(invalidDelta)return Bad("MIDI delta time");
        Emit(0,0xff,0x2f,0);
        using var file = new MemoryStream();
        file.Write("MThd"u8);
        file.Write(new byte[]{0,0,0,6,0,0,0,1,1,224});
        file.Write("MTrk"u8);
        Span<byte> size=stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size,(int)track.Length);
        file.Write(size);
        track.WriteTo(file);
        return new Result(file.ToArray(), Title:ResponseText("title"), FileName:ResponseText("File Name"));
    }
}
