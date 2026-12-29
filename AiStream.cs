using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Bawami;

internal static class AiStream
{
    internal static async Task<string> Read(HttpResponseMessage response, AiProvider provider, CancellationToken token)
    {
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var reader = new StreamReader(stream,Encoding.UTF8);
        var output = new StringBuilder();
        var packet = new StringBuilder();
        var trace = new GenerationTrace();
        bool finished=false;
        int bytes=0, frames=0;
        Debug.WriteLine($"[AI] {provider} streaming started");

        void Append(string? part)
        {
            if(string.IsNullOrEmpty(part))return;
            output.Append(part);
            trace.Accept(part);
        }

        void Process(string payload)
        {
            if(payload.Trim()=="[DONE]"){finished=true;return;}
            frames++;
            using var doc=JsonDocument.Parse(payload);
            var root=doc.RootElement;
            if(root.TryGetProperty("error",out var err) && err.ValueKind!=JsonValueKind.Null)
                throw AiApiErrors.FromPayload(payload);
            string? reason=null;
            if(provider==AiProvider.Google)
            {
                if(!root.TryGetProperty("candidates",out var items) || items.GetArrayLength()==0)return;
                var item=items[0];
                if(item.TryGetProperty("content",out var content) && content.TryGetProperty("parts",out var parts))
                    foreach(var part in parts.EnumerateArray())
                        if((!part.TryGetProperty("thought",out var thought)||thought.ValueKind!=JsonValueKind.True)
                            && part.TryGetProperty("text",out var text)) Append(text.GetString());
                if(item.TryGetProperty("finishReason",out var end))reason=end.GetString();
            }
            else if(provider==AiProvider.Anthropic)
            {
                var type=root.GetProperty("type").GetString();
                if(type=="message_stop"){finished=true;return;}
                if(type=="content_block_start" && root.TryGetProperty("content_block",out var block)
                    && block.GetProperty("type").GetString()=="text")Append(block.GetProperty("text").GetString());
                if(root.TryGetProperty("delta",out var delta))
                {
                    if(type=="content_block_delta" && delta.GetProperty("type").GetString()=="text_delta")
                        Append(delta.GetProperty("text").GetString());
                    if(delta.TryGetProperty("stop_reason",out var end))reason=end.GetString();
                }
            }
            else
            {
                if(!root.TryGetProperty("choices",out var choices)||choices.GetArrayLength()==0)return;
                var choice=choices[0];
                if(choice.TryGetProperty("delta",out var delta) && delta.ValueKind==JsonValueKind.Object &&
                    delta.TryGetProperty("content",out var content) && content.ValueKind==JsonValueKind.String)
                    Append(content.GetString());
                if(choice.TryGetProperty("finish_reason",out var end))reason=end.GetString();
            }
            if(string.IsNullOrEmpty(reason))return;
            if(reason is "length" or "MAX_TOKENS" or "max_tokens")
                throw new InvalidDataException("Output limit reached. Request a simpler arrangement.");
            if(reason is not ("stop" or "STOP" or "end_turn" or "stop_sequence"))
                throw AiApiErrors.FromPayload($"{{\"status\":\"{reason}\"}}");
            finished=true;
        }

        while(!finished)
        {
            string? line=await reader.ReadLineAsync(token).ConfigureAwait(false);
            if(line==null || line.Length==0)
            {
                if(packet.Length>0)
                {
                    try { Process(packet.ToString()); }
                    catch(JsonException) { Debug.WriteLine($"[AI] Malformed stream frame {frames}"); throw; }
                    packet.Clear();
                }
                if(line==null)break;
                continue;
            }
            bytes+=Encoding.UTF8.GetByteCount(line);
            if(bytes>16_000_000)throw new InvalidDataException("Provider returned an error.");
            if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
            if(packet.Length>0)packet.Append('\n');
            packet.Append(line.AsSpan(5).TrimStart());
        }
        token.ThrowIfCancellationRequested();
        Debug.WriteLine($"[AI] frames={frames} chars={output.Length} complete={finished}");
        if(!finished || output.Length==0)throw new InvalidDataException("No complete JSON object returned.");
        return output.ToString();
    }

    // Inspect only complete numeric tuples inside "notes". Never log arbitrary response text.
    sealed class GenerationTrace
    {
#if DEBUG
        readonly StringBuilder word=new();
        readonly StringBuilder tuple=new();
        bool quoted,escaped,notesKey,afterColon;
        int depth,notesDepth,pattern,number;
#endif
        [Conditional("DEBUG")]
        internal void Accept(string fragment)
        {
#if DEBUG
            foreach(char c in fragment)
            {
                if(quoted)
                {
                    if(escaped){escaped=false;continue;}
                    if(c=='\\'){escaped=true;continue;}
                    if(c=='"')
                    {
                        quoted=false;
                        notesKey=word.ToString().Equals("notes",StringComparison.OrdinalIgnoreCase);
                        if(notesDepth>0 && depth==notesDepth+1 && word.Length<=10)tuple.Append(word);
                    }
                    else if(word.Length<11)word.Append(c);
                    continue;
                }
                if(c=='"'){word.Clear();quoted=true;continue;}
                if(char.IsWhiteSpace(c))continue;
                if(c==':' && notesKey){afterColon=true;notesKey=false;continue;}
                notesKey=false;
                if(c=='[')
                {
                    depth++;
                    if(afterColon){notesDepth=depth;pattern++;number=0;Debug.WriteLine($"[AI generating] pattern={pattern-1}");}
                    else if(notesDepth>0 && depth==notesDepth+1)tuple.Clear();
                }
                else if(c==']')
                {
                    if(notesDepth>0 && depth==notesDepth+1)Report();
                    if(depth==notesDepth)notesDepth=0;
                    depth=Math.Max(0,depth-1);
                }
                else if(notesDepth>0 && depth==notesDepth+1 && tuple.Length<100)tuple.Append(c);
                afterColon=false;
            }
#endif
        }
#if DEBUG
        void Report()
        {
            int index=number++;
            // Debug console I/O for every note can dominate generation on a
            // long arrangement. Keep the live event trace useful but sampled.
            if(index!=0 && (index&127)!=0)return;
            string raw=tuple.ToString();
            var values=raw.Split(',');
            if(values.Length!=5 || !int.TryParse(values[0],out int start) ||
                !int.TryParse(values[1],out int length) || !int.TryParse(values[2],out int channel) ||
                !int.TryParse(values[3],out int pitch) || !int.TryParse(values[4],out int velocity) ||
                start<0 || length<1 || channel is <0 or >16 || pitch is <0 or >127 || velocity is <1 or >127)
            {
                Debug.WriteLine($"[AI generating] pattern={pattern-1} invalid tuple index={index} values=[{raw}]");
                return;
            }
            string prefix=$"[AI generating] pattern={pattern-1} index={index} ch={channel} note={pitch}";
            Debug.WriteLine($"{prefix} Note On step={start} velocity={velocity}");
            Debug.WriteLine($"{prefix} Note Off step={(long)start+length} velocity=0");
        }
#endif
    }
}
