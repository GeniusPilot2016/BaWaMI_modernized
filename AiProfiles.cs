using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Bawami;

internal sealed class AiProfile
{
    public string Model { get; set; } = "";
    public string Key { get; set; } = "";
}

internal static class AiProfiles
{
    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BaWaMI-WPF", "AI");
    static string PreferredFile => Path.Combine(Folder, "last-provider.txt");

    static string FileFor(AiProvider provider) => Path.Combine(Folder, provider + ".dpapi.b64");

    internal static AiProvider Preferred()
    {
        try
        {
            string saved = File.ReadAllText(PreferredFile).Trim();
            if (Enum.TryParse(saved, true, out AiProvider preferred) && Enum.IsDefined(preferred))
                return preferred;
        }
        catch (Exception) { }
        try { return Enum.GetValues<AiProvider>().OrderByDescending(p => File.GetLastWriteTimeUtc(FileFor(p))).First(); }
        catch (Exception) { return AiProvider.Google; }
    }

    // Remember provider selection independently of when its API key was edited.
    internal static void SetPreferred(AiProvider provider)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temporary = Path.Combine(Folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temporary, provider.ToString());
                File.Move(temporary, PreferredFile, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        catch (Exception) { /* A preference write must not prevent music creation. */ }
    }

    internal static bool TryRead(AiProvider provider, out AiProfile profile)
    {
        profile = new();
        try
        {
            string path = FileFor(provider);
            if (!File.Exists(path)) return true;
            byte[] encrypted = Convert.FromBase64String(File.ReadAllText(path));
            byte[] data = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            try
            {
                var saved = JsonSerializer.Deserialize<AiProfile>(data);
                if (saved?.Model == null || saved.Key == null) return false;
                profile = saved;
                return true;
            }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (Exception) { return false; }
    }

    internal static void Save(AiProvider provider, AiProfile profile)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(profile);
        byte[] encrypted;
        try { encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(data); }

        Directory.CreateDirectory(Folder);
        string temp = Path.Combine(Folder, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, Convert.ToBase64String(encrypted));
            File.Move(temp, FileFor(provider), true);
        }
        finally { File.Delete(temp); }
    }

    internal static void Remove(AiProvider provider)
    {
        if (Directory.Exists(Folder)) File.Delete(FileFor(provider));
    }
}
