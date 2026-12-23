using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using System.IO;

namespace Bawami.Engine;

// Signed PcSpeaker module interface (PawnIO.Modules, ioctl_batch).
// No general-purpose port I/O, legacy driver, or Windows Beep fallback.
public sealed class PcSpeaker : IDisposable
{
    const uint Load = (41394u << 16) | (0x821u << 2);
    const uint Execute = (41394u << 16) | (0x841u << 2);
    readonly SafeFileHandle handle;
    int lastDivisor = -1;
    int directGate = -1;
    // Two copies of Bawami fighting over the same timer would make for some very peculiar music.
    readonly Mutex lease = new(false, @"Local\Bawami.Wpf.PcSpeaker");
    bool owned, disposed;
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr sec,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,uint inputSize,IntPtr output,uint outputSize,out uint returned,IntPtr overlapped);
    static long Cmd(int opcode,int payload) => ((long)opcode << 56) | (uint)payload;
    static byte[] EncodeBatch(params long[] commands)
    {
        byte[] data=new byte[32+commands.Length*8];
        Encoding.ASCII.GetBytes("ioctl_batch").CopyTo(data,0);
        Buffer.BlockCopy(commands,0,data,32,commands.Length*8);
        return data;
    }
    static readonly byte[] DirectLow=EncodeBatch(Cmd(5,0x300));
    static readonly byte[] DirectHigh=EncodeBatch(Cmd(5,0x302));
    static Exception Error(string msg) => new Win32Exception(Marshal.GetLastWin32Error(),msg + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
    public const string ModuleResourceName = "BaWaMI.Wpf.Modules.PcSpeaker.bin";
    public static bool HasEmbeddedModule =>
        typeof(PcSpeaker).Assembly.GetManifestResourceInfo(ModuleResourceName) != null;

    static byte[] ReadEmbeddedModule()
    {
        using var resource = typeof(PcSpeaker).Assembly.GetManifestResourceStream(ModuleResourceName)
            ?? throw new FileNotFoundException("PcSpeaker.bin is not embedded. Place the signed module in Modules/PcSpeaker.bin and rebuild BaWaMI.");
        using var data = new MemoryStream();
        resource.CopyTo(data);
        if(data.Length==0) throw new InvalidDataException("The embedded PcSpeaker.bin module is empty.");
        return data.ToArray();
    }

    internal sealed class OpenError(int code) : Win32Exception(code,
        "Cannot open PawnIO: " + new Win32Exception(code).Message) { }

    internal static PcSpeaker OpenForDetection() => new(true);
    public PcSpeaker() : this(false) { }

    PcSpeaker(bool detecting)
    {
        var data=ReadEmbeddedModule();
        try { owned=lease.WaitOne(0); } catch(AbandonedMutexException) { owned=true; }
        if(!owned) { lease.Dispose(); throw new InvalidOperationException("PC speaker is already in use by another instance."); }
        handle=CreateFile(@"\\?\GLOBALROOT\Device\PawnIO",0xC0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
        try
        {
            if(handle.IsInvalid) throw new OpenError(Marshal.GetLastWin32Error());
            if(!DeviceIoControl(handle,Load,data,(uint)data.Length,IntPtr.Zero,0,out _,IntPtr.Zero)) throw Error("PawnIO rejected PcSpeaker.bin");
            if (detecting) lastDivisor = 0; // Do not silence another application on open/close.
            else Silence();
        }
        catch { handle.Dispose(); lease.ReleaseMutex(); lease.Dispose(); throw; }
    }
    [DllImport("kernel32.dll", EntryPoint="DeviceIoControl", SetLastError=true)]
    static extern bool ExecuteRead(SafeFileHandle h,uint code,byte[] input,uint inputSize,
        [Out] long[] output,uint outputSize,out uint returned,IntPtr overlapped);

    long[] ReadBatch(params long[] commands)
    {
        var data = EncodeBatch(commands);
        var result = new long[commands.Length];
        uint bytes = (uint)(result.Length * sizeof(long));
        if (!ExecuteRead(handle,Execute,data,(uint)data.Length,result,bytes,out uint returned,IntPtr.Zero))
            throw Error("PawnIO speaker read failed");
        if (returned < bytes) throw new InvalidDataException("Incomplete PawnIO speaker response.");
        return result;
    }

    // Adapted from NeoBleeper (GeniusPilot2016, GPL-3.0-or-later).
    // Test the timer gate with audio output muted. Restore both control bits
    // within the batch and again on error. Never interrupt an occupied gate.
    internal bool CheckTimer()
    {
        long read = Cmd(6,0);
        int original = (int)ReadBatch(read)[0] & 3;
        if (original != 0) throw new InvalidOperationException("The speaker control bits are already in use.");
        var commands = new List<long> {
            Cmd(5,0x300), read, Cmd(1,0xB6), Cmd(2,PitMath.Divisor(9000)), Cmd(5,0x301), read
        };
        for (int i=0;i<10;i++) { commands.Add(Cmd(7,20)); commands.Add(read); }
        commands.Add(Cmd(5,0x300 | original));
        try
        {
            return TimerResponded(ReadBatch(commands.ToArray()));
        }
        finally { Batch(Cmd(5,0x300 | original)); }
    }

    internal static bool TimerResponded(ReadOnlySpan<long> result)
    {
        if (result.Length != 27 || (result[1] & 3) != 0 || (result[5] & 3) != 1) return false;
        for (int i=7;i<result.Length-1;i+=2)
            if ((result[i] & 3) == 1 && ((result[i] ^ result[5]) & 0x20) != 0) return true;
        return false;
    }

    void Batch(params long[] commands)
    {
        SendBatch(EncodeBatch(commands));
    }
    void SendBatch(byte[] data)
    {
        if(!DeviceIoControl(handle,Execute,data,(uint)data.Length,IntPtr.Zero,0,out _,IntPtr.Zero)) throw Error("PcSpeaker ioctl_batch failed");
    }
    public int CurrentDivisor=>Math.Max(0,lastDivisor);
    public void Tone(double hz)
    {
        if(!double.IsFinite(hz)||hz<=0){Silence();return;}
        SetDivisor(PitMath.Divisor(hz));
    }
    // Rev134 x86 0x4E0769 uses integer division by the rounded frequency.
    public void PercussionTone(double hz)
    {
        int divisor=SpeakerPercussion.PercussionDivisor(hz);
        if(divisor==0){Silence();return;}
        SetDivisor(divisor);
    }
    void SetDivisor(int divisor)
    {
        if(directGate<0&&lastDivisor==divisor)return;
        if(lastDivisor<=0||directGate>=0) Batch(Cmd(5,0x300),Cmd(1,0xB6),Cmd(2,divisor),Cmd(5,0x303));
        else Batch(Cmd(2,divisor));
        lastDivisor=divisor;directGate=-1;
    }
    // PawnIO's signed module opcode 5 updates the speaker-control bits.
    // Clear timer gate (bit 0) and drive the speaker directly with bit 1.
    // No PIT divisor is emitted for noise, as documented for /pitdump.
    public void DirectGate(bool high)
    {
        int state=high?1:0;
        if(directGate==state)return;
        SendBatch(high?DirectHigh:DirectLow);
        directGate=state;lastDivisor=0;
    }
    // Clear the actual output gate, even if the cached state claims everything is quiet.
    internal void ForceSilence()
    {
        SendBatch(DirectLow);
        lastDivisor=0;directGate=-1;
    }
    public void Silence()
    {
        if(lastDivisor==0&&directGate<0)return;
        ForceSilence();
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        try { Silence(); } finally { handle.Dispose(); if(owned)lease.ReleaseMutex();lease.Dispose(); }
    }
}
