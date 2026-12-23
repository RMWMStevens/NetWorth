namespace NetWorth.Tests;

/// <summary>A small git repository with the real .gitignore and hooks of this one, and a remote.</summary>
public sealed class GuardRepository : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _base;
    private readonly string _folder;
    private int _pushes;

    public GuardRepository()
    {
        CopyGuard(_temp);
        _folder = _temp.PathTo("work");
        Git("init", "--quiet", "--initial-branch=main");
        Git("config", "core.hooksPath", ".githooks");
        // A setting of a PC that would hide what a merge commit adds, to see that the check overrides it.
        Git("config", "log.diffMerges", "off");
        _temp.Run(_temp.Root, "git", "init", "--quiet", "--bare", "remote.git");
        Git("remote", "add", "origin", _temp.PathTo("remote.git"));
        Git("add", "--all");
        Succeeds(Git("commit", "--quiet", "--message=Add the guard"));
        Succeeds(Git("push", "--quiet", "origin", "main"));
        _base = Git("rev-parse", "HEAD").Output.Trim();
    }

    /// <summary>Puts the list of allowed files and the hooks in the folder "work".</summary>
    public static void CopyGuard(TempFolder temp)
    {
        var files = new[] { ".gitignore" }.Concat(Directory.GetFiles(Path.Combine(OfflineTests.RepositoryRoot(), ".githooks")).Select(file => $".githooks/{Path.GetFileName(file)}"));
        foreach (var file in files)
        {
            var target = temp.PathTo($"work/{file}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // A copy keeps the right to run the file.
            File.Copy(Path.Combine(OfflineTests.RepositoryRoot(), file), target);
        }
    }

    public (int ExitCode, string Output) Git(params string[] arguments) => _temp.Run(_folder, "git", arguments);

    public void Write(string path, string content) => _temp.Write($"work/{path}", content);

    /// <summary>Writes a file and adds it with force, as someone who ignores the list would.</summary>
    public void Add(string path, string content)
    {
        Write(path, content);
        Succeeds(Git("add", "--force", "--", path));
    }

    /// <summary>Writes the bytes as they are and adds with force, as someone who ignores the list would.</summary>
    public void AddBytes(string path, byte[] content)
    {
        var full = _temp.PathTo($"work/{path}");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        Succeeds(Git("add", "--force", "--", path));
    }

    /// <summary>Commits past the hooks.</summary>
    public void CommitUnchecked(string path, string content, string message = "Add")
    {
        Add(path, content);
        Succeeds(Git("commit", "--quiet", "--no-verify", $"--message={message}"));
    }

    public (int ExitCode, string Output) Push() => Git("push", "--quiet", "origin", $"HEAD:refs/heads/test-{++_pushes}");

    /// <summary>What CI runs: the check over every commit since the start of the test.</summary>
    public (int ExitCode, string Output) CheckRange() => Git("-c", "alias.check=!.githooks/check", "check", "range", $"{_base}..HEAD");

    public void Reset()
    {
        Succeeds(Git("reset", "--quiet", "--hard", _base));
        Succeeds(Git("clean", "--quiet", "--force", "-d", "-x"));
    }

    public void Dispose() => _temp.Dispose();

    private static void Succeeds((int ExitCode, string Output) result) => Assert.True(result.ExitCode == 0, result.Output);
}
