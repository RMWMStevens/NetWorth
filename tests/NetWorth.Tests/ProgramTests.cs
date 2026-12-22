using NetWorth.App;

namespace NetWorth.Tests;

public class ProgramTests
{
    [Fact]
    public void Run_StartThrows_ShowsWhyAndReturns1()
    {
        var shown = new List<string>();

        var exitCode = Program.Run(() => throw new IOException("language.txt is locked"), shown.Add);

        Assert.Equal(1, exitCode);
        Assert.Contains("language.txt is locked", Assert.Single(shown), StringComparison.Ordinal);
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
