using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NetWorth.App;

internal static class CrashReports
{
    /// <summary>
    /// Tells Windows to send no error report for this app, for this Windows account. A report holds
    /// parts of the memory of the app, and would be the one way data leaves the PC.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void TurnOff() =>
        Marshal.ThrowExceptionForHR(WerAddExcludedApplication(Path.GetFileName(Environment.ProcessPath!), allUsers: false));

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WerAddExcludedApplication(string exeName, [MarshalAs(UnmanagedType.Bool)] bool allUsers);
}
