using System.Globalization;
using System.IO;

namespace Bawami.Engine;

internal static class InstrumentEdits
{
    internal static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BaWaMI-WPF", "Instruments");

    internal static string FileName(string folder, InstrumentChoice c) =>
        Path.Combine(folder, $"{c.Program:D3}_{c.Msb:D3}_{c.Lsb:D3}.txt");

    internal static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    // An instrument file is meant to describe a sound. Infinity is not a particularly useful setting. :)
    internal static bool IsValid(string key, double v)
    {
        if (!double.IsFinite(v)) return false;
        return key switch
        {
            "OscWave" => v is >= 0 and <= 5 && v == Math.Truncate(v),
            "DecayStyle" => v is 0 or 1 or 2,
            "AttackIsLin" or "ReleaseIsLin" or "LPUsing" or "LPEnvLink" => v is 0 or 1,
            "AttackStart" or "DecaySpeed" or "SustainLevel" or "ReleaseSpeed" or
            "LPVelRatio" or "DistLevel" or "ModToVol" or "MultiVol1" or "MultiVol2" => v is >= 0 and <= 1,
            "LPFreqMax" or "LPFreqMin" => v is >= -22050 and <= 22050,
            "LPVelCurve" => v is >= 0 and <= 16,
            "LPFreqNote" => v is >= -32 and <= 32,
            "LPResonance" => v is >= 0.5 and <= 8,
            "NoiseBaseFreq" => v == 0 || v is >= 50 and <= 1000000,
            "AttackSpeed" or "VolBoost" or "DistAfterVol" => v is > 0 and <= 32,
            "MultiNote1" or "MultiNote2" or "ModToFreq" or "ModAutoDepth" => v is >= 0 and <= 32,
            "ModAutoDelay" => v is >= 0 and <= 3600,
            _ => false
        };
    }

    // Keep the edited values in the user folder so the supplied instrument can be brought back.
    internal static void Save(string folder, InstrumentChoice choice, IReadOnlyDictionary<string,double> changes)
    {
        string file = FileName(folder, choice);
        if (changes.Count == 0)
        {
            if (Directory.Exists(folder)) File.Delete(file);
            return;
        }
        foreach (var pair in changes)
            if (!IsValid(pair.Key, pair.Value)) throw new InvalidDataException($"Invalid value for {pair.Key}.");

        Directory.CreateDirectory(folder);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temp, changes.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + " " + p.Value.ToString("R", CultureInfo.InvariantCulture)));
            File.Move(temp, file, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
