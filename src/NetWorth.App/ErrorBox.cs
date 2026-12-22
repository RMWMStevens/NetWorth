using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NetWorth.App;

/// <summary>The message box of Windows itself: it also works when the app's own window cannot.</summary>
internal static class ErrorBox
{
    private const uint ErrorIcon = 0x10;

    [SupportedOSPlatform("windows")]
    public static void Show(string text) => _ = MessageBoxW(IntPtr.Zero, text, "NetWorth", ErrorIcon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
