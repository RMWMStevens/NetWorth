using NetWorth.Lib;

namespace NetWorth.Tests;

public sealed class DataPathTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void OutsideGit_PlainFolder_ReturnsTheFullPath()
    {
        Assert.Equal(_temp.PathTo("data/networth.db"), DataPath.OutsideGit(_temp.Root + "/data/../data/networth.db"));
    }

    [Theory]
    [InlineData("clone")]
    [InlineData("clone/networth.db")]
    [InlineData("clone/backups/2026/networth.bak")]
    [InlineData("clone/.git/networth.db")]
    public void OutsideGit_InsideAClone_Throws(string path)
    {
        Directory.CreateDirectory(_temp.PathTo("clone/.git"));

        var error = Assert.Throws<KnownErrorException>(() => DataPath.OutsideGit(_temp.PathTo(path)));
        Assert.Equal(ErrorKind.InsideGitFolder, error.Kind);
    }

    [Fact]
    public void OutsideGit_InsideAWorktree_Throws()
    {
        _temp.Write("worktree/.git", "gitdir: elsewhere");

        Assert.Throws<KnownErrorException>(() => DataPath.OutsideGit(_temp.PathTo("worktree/export.csv")));
    }

    [Fact]
    public void OutsideGit_ThroughALinkIntoAClone_Throws()
    {
        Directory.CreateDirectory(_temp.PathTo("clone/.git"));
        Directory.CreateDirectory(_temp.PathTo("clone/data"));
        Link(_temp.PathTo("link"), _temp.PathTo("clone/data"));

        Assert.Throws<KnownErrorException>(() => DataPath.OutsideGit(_temp.PathTo("link/networth.db")));
        // The link goes first: removing the whole folder with a junction in it fails on Windows.
        Directory.Delete(_temp.PathTo("link"));
    }

    [Fact]
    public void OutsideStack_InsideASyncedFolder_Throws()
    {
        var folders = new[] { _temp.PathTo("stack-sync") };

        var error = Assert.Throws<KnownErrorException>(() => DataPath.OutsideStack(_temp.PathTo("stack-sync/backups"), folders));
        Assert.Equal(ErrorKind.InsideStackFolder, error.Kind);
    }

    [Fact]
    public void OutsideStack_BesideASyncedFolder_AllowsIt()
    {
        var folders = new[] { _temp.PathTo("stack-sync") };

        Assert.Equal(_temp.PathTo("stack-sync2/backups"), DataPath.OutsideStack(_temp.PathTo("stack-sync2/backups"), folders));
    }

    [Fact]
    public void OutsideStack_ThroughALinkIntoASyncedFolder_Throws()
    {
        Directory.CreateDirectory(_temp.PathTo("stack-sync"));
        Link(_temp.PathTo("link"), _temp.PathTo("stack-sync"));

        var error = Assert.Throws<KnownErrorException>(() => DataPath.OutsideStack(_temp.PathTo("link/backups"), new[] { _temp.PathTo("stack-sync") }));
        Assert.Equal(ErrorKind.InsideStackFolder, error.Kind);
        // The configured folder reached through a link is resolved too.
        var throughLink = Assert.Throws<KnownErrorException>(() => DataPath.OutsideStack(_temp.PathTo("stack-sync/backups"), new[] { _temp.PathTo("link") }));
        Assert.Equal(ErrorKind.InsideStackFolder, throughLink.Kind);
        // The link goes first: removing the whole folder with a junction in it fails on Windows.
        Directory.Delete(_temp.PathTo("link"));
    }

    [Fact]
    public void StackFoldersFromConfig_ReadsTheLocalPaths()
    {
        var folders = DataPath.StackFoldersFromConfig(
            ["0\\Folders\\abc\\localPath=C:/[ STACK ]/one/", "1\\Folders\\def\\localPath=D:/two", "paused=false"]).ToList();

        Assert.Equal(2, folders.Count);
        Assert.EndsWith("one", folders[0]);
        Assert.EndsWith("two", folders[1]);
    }

    // A junction on Windows: unlike a symbolic link, it needs no extra right.
    private void Link(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            var (exitCode, output) = _temp.Run(_temp.Root, "cmd", "/c", "mklink", "/J", link, target);
            Assert.True(exitCode == 0, output);
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
    }
}
