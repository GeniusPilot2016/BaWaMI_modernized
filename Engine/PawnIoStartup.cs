using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Bawami.Engine;

// The player uses the device directly. Check for the installed library without
// executing native code from a registry path or the current working directory.
internal static class PawnIoStartup
{
    internal static Task<string?> Completion { get; private set; } = Task.FromResult<string?>(null);

    internal static void Begin(CancellationToken token)
    {
        if (RuntimeInformation.OSArchitecture != Architecture.X64 || !PcSpeaker.HasEmbeddedModule) return;
        Completion = Task.Run(() => EnsureInstalledAsync(token));
    }

    static bool HasLibrary()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\PawnIO");
        var folders = new[]
        {
            key?.GetValue("InstallDir") as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO"),
            Environment.SystemDirectory,
            AppContext.BaseDirectory
        };
        foreach (var folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) continue;
            if (File.Exists(Path.Combine(folder, "PawnIOLib.dll")) ||
                File.Exists(Path.Combine(folder, "x64", "PawnIOLib.dll")) ||
                File.Exists(Path.Combine(folder, "PawnIO.dll"))) return true;
        }
        return false;
    }

    static bool HasDriver()
    {
        using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
        return service != null;
    }

    // Do not keep popping up setup windows every time something is wrong with an existing installation.
    static async Task<string?> EnsureInstalledAsync(CancellationToken token)
    {
        try
        {
            // A missing service with a present DLL is handled by the manual
            // repair option on the PC speaker page, not by repeated elevation.
            if (HasLibrary()) return HasDriver() ? null :
                "PawnIO driver missing. Open Configuration > PC speaker to install it.";
            token.ThrowIfCancellationRequested();
            if (await PawnIoInstaller.InstallAsync(token))
                return "PawnIO installed. Restart Windows to finish setup.";
            if (!HasDriver() || !HasLibrary())
                return "PawnIO setup finished but installation could not be verified.";
            return "PawnIO installed.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return "PawnIO setup cancelled. Retry in Configuration > PC speaker.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("PawnIO startup: {0}", ex);
            return "PawnIO setup failed. Check Configuration > PC speaker.";
        }
    }
}
