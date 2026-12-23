// Detection adapted from NeoBleeper SoundRenderingEngine, Copyright (C) 2023
// GeniusPilot2016. GNU GPL v3 or later. See LICENSE.txt.
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Bawami.Engine;

internal enum SpeakerState { Ready, MissingDriver, DriverUnavailable, MissingModule, Unsupported, Busy, NotDetected, ProbeError }

internal readonly record struct SpeakerCheck(SpeakerState State, string Message, string? Detail = null)
{
    internal bool Ready => State == SpeakerState.Ready;
    internal bool CanInstall => State == SpeakerState.MissingDriver;
}

internal static class SpeakerDetection
{
    // The same present PNP0800 device IDs as the WMI check, without requiring WMI.
    const uint Present = 0x100;
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Get_Device_ID_ListW(string? filter, [Out] char[] ids, uint length, uint flags);

    internal static bool HasSpeakerId(string ids) =>
        ids.Split('\0', StringSplitOptions.RemoveEmptyEntries).Any(id =>
            id.Split('\\').Any(part => part.Equals("PNP0800", StringComparison.OrdinalIgnoreCase) ||
                                    part.Equals("*PNP0800", StringComparison.OrdinalIgnoreCase)));

    static bool PresentInWindows()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (CM_Get_Device_ID_List_SizeW(out uint length, null, Present) != 0 || length == 0) break;
            var ids = new char[length];
            if (CM_Get_Device_ID_ListW(null, ids, length, Present) == 0)
                return HasSpeakerId(new string(ids));
        }
        return false;
    }

    internal static bool IsSystemSpeakerExist() => Check(false).Ready;

    // A Windows device entry is useful evidence, but it does not establish that the output works.
    internal static SpeakerCheck Check(bool active)
    {
        if (RuntimeInformation.OSArchitecture != Architecture.X64)
            return new(SpeakerState.Unsupported, "PC speaker unavailable. This module requires x64 Windows.");
        if (!PcSpeaker.HasEmbeddedModule)
            return new(SpeakerState.MissingModule, "PcSpeaker.bin is missing. Rebuild with the signed module.");
        if (active)
            return new(SpeakerState.Ready, "PC speaker output is active. Hardware check skipped during playback.");
        try
        {
            bool listed = PresentInWindows();
            using var speaker = PcSpeaker.OpenForDetection();
            // A firmware declaration or a working timer interface is evidence of
            // support. Neither can establish that a physical buzzer is connected.
            if (listed)
                return new(SpeakerState.Ready, "Windows lists a PC speaker. PawnIO is ready.");
            return speaker.CheckTimer()
                ? new(SpeakerState.Ready, "PC speaker interface detected. PawnIO is ready.")
                : new(SpeakerState.NotDetected, "No PC speaker output detected. Check the motherboard speaker or use sound card output.");
        }
        catch (InvalidOperationException ex)
        {
            return new(SpeakerState.Busy, "PC speaker is busy. Stop other speaker software and recheck.", ex.Message);
        }
        catch (PcSpeaker.OpenError ex) when (ex.NativeErrorCode is 2 or 3)
        {
            using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return service == null
                ? new(SpeakerState.MissingDriver, "PawnIO is missing. Install it to check the PC speaker.")
                : new(SpeakerState.DriverUnavailable, "PawnIO is installed but unavailable. Restart Windows and recheck.", ex.Message);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
        {
            return new(SpeakerState.DriverUnavailable, "PawnIO access denied. Check driver permissions.", ex.Message);
        }
        catch (Exception ex)
        {
            return new(SpeakerState.ProbeError, "PC speaker check failed. Check the driver and signed module.", ex.Message);
        }
    }
}
