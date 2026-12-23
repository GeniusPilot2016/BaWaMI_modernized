using System.IO;
using System.Runtime.InteropServices;

namespace Bawami.Engine;

internal static class InstallerTrust
{
    // WINTRUST_FILE_INFO and WINTRUST_DATA, using native pointer alignment.
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfo
    {
        public uint Size;
        public IntPtr Path,Handle,Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public IntPtr Policy,Client;
        public uint Ui,Revocation,Choice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr State,Url;
        public uint Flags,Context;
        public IntPtr SignatureSettings;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);

    // Before letting setup anywhere near administrator privileges, ask Windows to verify its signature.
    internal static void Verify(string path)
    {
        var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var file=new FileInfo{Size=(uint)Marshal.SizeOf<FileInfo>()};
        var data=new TrustData{
            Size=(uint)Marshal.SizeOf<TrustData>(),
            Ui=2, // WTD_UI_NONE
            Choice=1, // WTD_CHOICE_FILE
            Flags=0x80 // check chain except root
        };
        try{
            file.Path=Marshal.StringToCoTaskMemUni(path);
            data.File=Marshal.AllocHGlobal((int)file.Size);
            Marshal.StructureToPtr(file,data.File,false);
            int status=WinVerifyTrust(new IntPtr(-1),ref action,ref data);
            if(status!=0)throw new InvalidDataException(
                $"Windows could not verify the PawnIO installer signature (0x{status:X8}). Setup was not started.");
        }finally{
            Marshal.FreeHGlobal(data.File);
            Marshal.FreeCoTaskMem(file.Path);
        }
    }
}
