using System.Globalization;
using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

public class ProgramTests
{
    [Fact]
    public void Run_StartThrows_ShowsWhyAndReturns1()
    {
        var shown = new List<string>();
        CultureInfo.CurrentCulture = new CultureInfo("en-US");
        CultureInfo.CurrentUICulture = new CultureInfo("nl-NL");

        var exitCode = Program.Run(() => throw new IOException("language.txt is locked"), shown.Add);

        Assert.Equal(1, exitCode);
        var message = Assert.Single(shown);
        Assert.Contains(Texts.For(Language.Dutch).Stopped, message, StringComparison.Ordinal);
        Assert.Contains("language.txt is locked", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_StartEnds_ReturnsItsExitCodeAndShowsNothing()
    {
        var shown = new List<string>();

        var exitCode = Program.Run(() => 0, shown.Add);

        Assert.Equal(0, exitCode);
        Assert.Empty(shown);
    }
}
