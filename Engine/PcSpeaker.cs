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
    readonly Mutex lease = new(false, @"Local\Bawami.Wpf.PcSpeaker");
    bool owned, disposed;
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr sec,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,uint inputSize,IntPtr output,uint outputSize,out uint returned,IntPtr overlapped);
    static long Cmd(int opcode,int payload) => ((long)opcode << 56) | (uint)payload;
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

    public PcSpeaker()
    {
        var data=ReadEmbeddedModule();
        try { owned=lease.WaitOne(0); } catch(AbandonedMutexException) { owned=true; }
        if(!owned) { lease.Dispose(); throw new InvalidOperationException("PC speaker is already in use by another instance."); }
        handle=CreateFile(@"\\?\GLOBALROOT\Device\PawnIO",0xC0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
        try
        {
            if(handle.IsInvalid) throw Error("Cannot open PawnIO; install the official driver and run with the required permissions");
            if(!DeviceIoControl(handle,Load,data,(uint)data.Length,IntPtr.Zero,0,out _,IntPtr.Zero)) throw Error("PawnIO rejected PcSpeaker.bin");
            Silence();
        }
        catch { handle.Dispose(); lease.ReleaseMutex(); lease.Dispose(); throw; }
    }
    void Batch(params long[] commands)
    {
        byte[] data=new byte[32+commands.Length*8];
        Encoding.ASCII.GetBytes("ioctl_batch").CopyTo(data,0);
        Buffer.BlockCopy(commands,0,data,32,commands.Length*8);
        if(!DeviceIoControl(handle,Execute,data,(uint)data.Length,IntPtr.Zero,0,out _,IntPtr.Zero)) throw Error("PcSpeaker ioctl_batch failed");
    }
    public int CurrentDivisor=>Math.Max(0,lastDivisor);
    public void Tone(double hz)
    {
        if(!double.IsFinite(hz)||hz<=0){Silence();return;}
        int divisor=PitMath.Divisor(hz);
        if(lastDivisor==divisor)return;
        if(lastDivisor<=0) Batch(Cmd(5,0x300),Cmd(1,0xB6),Cmd(2,divisor),Cmd(5,0x303));
        else Batch(Cmd(2,divisor));
        lastDivisor=divisor;
    }
    public void Silence()
    {
        if(lastDivisor==0)return;
        Batch(Cmd(5,0x300)); lastDivisor=0;
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        try { Silence(); } finally { handle.Dispose(); if(owned)lease.ReleaseMutex();lease.Dispose(); }
    }
}
