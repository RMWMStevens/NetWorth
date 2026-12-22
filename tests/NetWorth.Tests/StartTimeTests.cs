using NetWorth.App;

namespace NetWorth.Tests;

/// <summary>The start-time record: one line per start in the data folder.</summary>
public sealed class StartTimeTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Append_WritesOneLinePerStart()
    {
        StartTime.Append(_temp.PathTo("data"), 183);
        StartTime.Append(_temp.PathTo("data"), 2400);

        var lines = File.ReadAllLines(_temp.PathTo("data/start-times.txt"));
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z 183", lines[0]);
        Assert.Matches(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z 2400", lines[1]);
    }

    [Fact]
    public void Append_WithoutAFolder_WritesNothing()
    {
        StartTime.Append(null, 183);

        Assert.False(Directory.Exists(_temp.PathTo("data")));
    }
}
