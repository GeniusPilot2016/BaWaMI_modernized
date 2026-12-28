using Bawami.Engine;
using System.Globalization;
using System.IO;

namespace Bawami;

internal sealed class Rev134Arguments
{
    public string? FileName, Destination, Seek;
    public int? PlayNow, Quality;
    public bool NoSave, Speaker, Silent, ConsoleMode, Invisible;
    public int InfoLevel;
    public byte[]? StdMidiSeparator;
    public (int Interval, int Seconds, int Silence)? PitDump;
    readonly List<Action<Synth>> edits = new();

    public void Apply(Synth synth) { foreach (var edit in edits) edit(synth); }

    // The old command-line switches are still handy, particularly when converting files in batches.
    public static Rev134Arguments Parse(string[] args, AppSettings settings, bool clipboard = false)
    {
        var result = new Rev134Arguments();
        for (int i = 0; i < args.Length; i++)
        {
            string key = args[i].ToLowerInvariant();
            string Next() => ++i < args.Length ? args[i] : throw new FormatException($"Missing argument for {key}");
            int Number(int max, int min = 0) => int.TryParse(Next(), out int n) && n >= min && n <= max ? n : throw new FormatException($"Invalid value for {key}");
            bool Flag() => Number(1) == 1;
            if (key == "/multimute")
            {
                string digits = Next();
                if (!digits.All(Uri.IsHexDigit)) throw new FormatException("Invalid channel mask");
                foreach (char digit in digits)
                {
                    int index = Convert.ToInt32(digit.ToString(), 16);
                    result.edits.Add(s => s.Mute(index, true));
                }
                continue;
            }
            if (key is "/ocv" or "/oce" or "/ocr" or "/occ" or "/oci" or "/ocp")
            {
                int ch = Number(16, 1) - 1;
                if (key == "/oci")
                {
                    string[] parts = Next().Split('_');
                    if (parts.Length is not (1 or 3) || parts.Any(x => x.Length != 3 || !x.All(char.IsAsciiDigit) || int.Parse(x) > 127))
                        throw new FormatException("Use 000 or 000_000_000 for an instrument.");
                    var p = parts.Select(x => int.Parse(x)).ToArray();
                    result.edits.Add(s => s.SetOverride(ch, s.Overrides()[ch] with { Program = p[0], Msb = p.ElementAtOrDefault(1), Lsb = p.ElementAtOrDefault(2) }));
                }
                else
                {
                    int v = Number(key == "/ocp" ? 1 : 127);
                    result.edits.Add(s => {
                        var o = s.Overrides()[ch];
                        var c = s.CurrentInstrument(ch);
                        s.SetOverride(ch, key switch
                        {
                            "/ocv" => o with { Volume = v },
                            "/oce" => o with { Expression = v },
                            "/ocr" => o with { Reverb = v },
                            "/occ" => o with { Chorus = v },
                            _ => o with { Drum = v == 1, Program = c.Program, Msb = c.Msb, Lsb = c.Lsb }
                        });
                    });
                }
                continue;
            }
            if (clipboard) throw new FormatException("Only channel override parameters are accepted here.");
            var engine = settings.Engine;
            switch (key)
            {
                case "/new": break;
                case "/nosave": result.NoSave = true; break;
                case "/console": result.ConsoleMode = true; break;
                case "/invisible": result.Invisible = true; break;
                case "/infolevel": result.InfoLevel = Number(2); break;
                case "/stdmidi":
                    string separator = Next();
                    if (separator.Length % 2 != 0 || !separator.All(Uri.IsHexDigit))
                        throw new FormatException("Specify the MIDI message separator as an even number of hexadecimal digits.");
                    result.StdMidiSeparator = Convert.FromHexString(separator);
                    break;
                case "/pcspk": result.Speaker = true; break;
                case "/nosound": result.Silent = true; break;
                case "/pitdump":
                    int interval = Number(65535, 1), seconds = Number(int.MaxValue, 1);
                    string hex = Next();
                    if (hex.Length != 4 || !hex.All(Uri.IsHexDigit)) throw new FormatException("Specify the silence interval as four hex digits.");
                    if ((seconds * 1000L + interval - 1) / interval > Array.MaxLength / 2)
                        throw new FormatException("The requested PIT capture is too large.");
                    result.PitDump = (interval, seconds, Convert.ToInt32(hex[..2], 16) + 256 * Convert.ToInt32(hex[2..], 16));
                    break;
                case "/playnow": result.PlayNow = Number(2); break;
                case "/seek": result.Seek = Next(); break;
                case "/loop": settings.Loop = Flag(); break;
                case "/mastervol": settings.Gain = Number(100) / 100d; break;
                case "/guifps": settings.Fps = Number(6, 1) * 10; break;
                case "/stereowidth": settings.Engine = engine with { Stereo = Number(100) / 100d }; break;
                case "/maxdetune": settings.Engine = engine with { Detune = Number(50) / 100d }; break;
                case "/maxnumoscs": settings.Engine = engine with { Polyphony = Number(256, 1) }; break;
                case "/8bitmix": settings.Engine = engine with { Mix8Bit = Flag() }; break;
                case "/usefilters": settings.Engine = engine with { Filters = Flag() }; break;
                case "/useeffects": settings.Engine = engine with { Effects = Flag() }; break;
                case "/useretro": settings.Engine = engine with { RetroPercussion = Flag() }; break;
                case "/useglitches": settings.Engine = engine with { Glitches = Flag() }; break;
                case "/writeoggonly":
                case "/writewavonly":
                    if (result.Destination != null) throw new FormatException("Choose a single export destination.");
                    if (key == "/writeoggonly") result.Quality = Number(10);
                    string path = Next();
                    while (path.StartsWith('[') && !path.EndsWith(']')) path += " " + Next();
                    if (path.StartsWith('[')) path = path[1..^1];
                    if (!Path.GetExtension(path).Equals(result.Quality.HasValue ? ".ogg" : ".wav", StringComparison.OrdinalIgnoreCase))
                        throw new FormatException("The export extension must match the requested format.");
                    result.Destination = Path.GetFullPath(path);
                    break;
                default:
                    if (key.StartsWith('/') || result.FileName != null) throw new FormatException($"Unexpected argument {args[i]}");
                    result.FileName = Path.GetFullPath(args[i]); break;
            }
        }
        if (result.Destination != null && (result.FileName == null || string.Equals(result.FileName, result.Destination, StringComparison.OrdinalIgnoreCase)))
            throw new FormatException("Specify a MIDI file and a separate export path.");
        if ((result.Invisible || result.ConsoleMode) && result.FileName != null) { result.PlayNow = 2; result.NoSave = true; settings.Loop = false; }
        else if (result.Invisible) result.Invisible = false;
        return result;
    }

    public double StartTime(MidiSong song)
    {
        double t = 0;
        if (Seek is string raw && song.Messages.Count > 0)
        {
            string value = raw.ToLowerInvariant();
            double ParseNumber(string x) => double.TryParse(x, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : throw new FormatException("Invalid seek position");
            if (value.EndsWith('%'))
            {
                double ratio = Math.Clamp(ParseNumber(value[..^1]) / 100, 0, 1);
                t = song.Messages[Math.Min(song.Messages.Count - 1, (int)(song.Messages.Count * ratio))].Time;
            }
            else
            {
                if (value.EndsWith("ms")) t = ParseNumber(value[..^2]) / 1000;
                else if (TimeSpan.TryParseExact(value, @"mm\:ss\.ff", CultureInfo.InvariantCulture, out var time)) t = time.TotalSeconds;
                else throw new FormatException("Use MM:SS.CC, a percentage or milliseconds for /seek.");
                t = song.Messages.LastOrDefault(m => m.Time <= t).Time;
            }
        }
        if (PlayNow == 2)
        {
            int index = song.Messages.FindIndex(m => m.Time >= t && (m.Status & 0xf0) == 0x90 && m.B > 0);
            if (index >= 0) t = song.Messages[index].Time;
        }
        return t;
    }

    // Generate a set of parameter switches which can be fed back into the same parser.
    public static string Copy(Synth synth)
    {
        var list = new List<string>();
        var state = synth.Snapshot(false);
        string mask = "";
        foreach (var c in state)
        {
            var o = c.Override;
            int n = c.Number;
            if (c.Muted) mask += (n - 1).ToString("x");
            if (o.Volume is int v) list.Add($"/ocv {n} {v}");
            if (o.Expression is int e) list.Add($"/oce {n} {e}");
            if (o.Reverb is int r) list.Add($"/ocr {n} {r}");
            if (o.Chorus is int h) list.Add($"/occ {n} {h}");
            if (o.Program is int p) list.Add($"/oci {n} {p:D3}_{o.Msb ?? 0:D3}_{o.Lsb ?? 0:D3}");
            if (o.Drum is bool d) list.Add($"/ocp {n} {(d ? 1 : 0)}");
        }
        if (mask.Length > 0) list.Add("/multimute " + mask);
        return string.Join(" ", list);
    }
}