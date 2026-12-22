using System.Diagnostics;
using Avalonia.Controls;
using NetWorth.DAL;

namespace NetWorth.App;

/// <summary>
/// Records how long a start takes, from the first line of <see cref="Program.Main"/> to the second
/// drawn frame of the first window, so the start-time check has numbers from real use. The target
/// is the first screen within 2 seconds. One line per start of a Release build goes into the file
/// start-times.txt in the data folder, and the script scripts/report-start-times.py reports the
/// median and flags the starts over 2 seconds. A record that cannot be written never stops a start.
/// </summary>
internal static class StartTime
{
    private const string FileName = "start-times.txt";

    private static readonly Stopwatch Clock = new();

    /// <summary>Starts the clock. Runs as the first line of Main.</summary>
    public static void Begin() => Clock.Restart();

    /// <summary>Appends one line once the second frame of the first window is drawn.</summary>
    public static void RecordAfterFirstFrames(TopLevel window) =>
        window.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ => Append(Vault.DefaultFolder, Clock.ElapsedMilliseconds)));

    // Internal so a test can check the file without a window.
    internal static void Append(string folder, long elapsedMilliseconds)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, FileName), $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} {elapsedMilliseconds}\n");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Best-effort: the app must start even when the folder cannot be written.
        }
    }
}
