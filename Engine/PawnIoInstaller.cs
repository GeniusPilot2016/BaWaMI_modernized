using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Bawami.Engine;

internal static class PawnIoInstaller
{
    // Keep the official release URL and the independently published file digest together.
    // https://community.chocolatey.org/packages/pawnio/2.2.0 (tools/PawnIO_setup.exe)
    const string Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
    const string Sha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
    static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(90),
        MaxResponseContentBufferSize = 32 * 1024 * 1024
    };

    // Prefer the included installer if there is one. Otherwise fetch the pinned release and check it before use.
    internal static async Task<bool> InstallAsync(CancellationToken cancellation)
    {
        var folder = Directory.CreateTempSubdirectory("BaWaMI-PawnIO-");
        string path = Path.Combine(folder.FullName, "PawnIO_setup.exe");
        try
        {
            using var embedded = typeof(PawnIoInstaller).Assembly.GetManifestResourceStream("BaWaMI.PawnIO_setup.exe");
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (embedded != null) await embedded.CopyToAsync(file, cancellation);
                else
                {
                    var data = await Client.GetByteArrayAsync(Url, cancellation);
                    await file.WriteAsync(data, cancellation);
                }
            }

            // Deny replacement/writes from verification through process exit.
            using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await SHA256.HashDataAsync(locked, cancellation);
            if (Convert.ToHexString(hash) != Sha256)
                throw new InvalidDataException("PawnIO 2.2.0 checksum mismatch. Setup was not started.");
            cancellation.ThrowIfCancellationRequested();
            await Task.Run(()=>InstallerTrust.Verify(path),cancellation);
            cancellation.ThrowIfCancellationRequested();
            using var setup = Process.Start(new ProcessStartInfo
            {
                FileName = path, WorkingDirectory = folder.FullName,
                UseShellExecute = true, Verb = "runas", Arguments = "-install -silent"
            }) ?? throw new InvalidOperationException("Windows could not launch PawnIO setup.");
            // Do not terminate a driver installation partway through.
            await setup.WaitForExitAsync();
            return setup.ExitCode switch
            {
                0 => false,
                3010 => true,
                _ => throw new InvalidOperationException($"PawnIO setup exited with code {setup.ExitCode}.")
            };
        }
        finally
        {
            try { File.Delete(path); folder.Delete(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
