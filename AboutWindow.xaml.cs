using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Bawami;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        var version = System.Reflection.Assembly
            .GetExecutingAssembly().GetName().Version!;

        VersionLabel.Text = $"Version {version.Major}.{version.Minor}.{version.Build}"
            + (version.Revision > 0 ? $" Revision {version.Revision}" : "");
    }
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNativeWindowColors();
    }

    private void ApplyNativeWindowColors()
    {
        var handle = new WindowInteropHelper(this).Handle;
        // COLORREF is 0x00BBGGRR. Keep the navy chrome but make its title
        // readable. On older Windows the unsupported color attributes are
        // ignored and the OS draws its normal native caption.
        int lightgray = 0x00F0F0F0;
        int black = 0x00000000;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref lightgray, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref black, sizeof(int));
    }
}
