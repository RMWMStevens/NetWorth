using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace NetWorth.Tests;

/// <summary>No data file and no bank number gets into the repository: the list, the hooks and CI.</summary>
public sealed class DataGuardTests : IClassFixture<GuardRepository>
{
    private static readonly string Iban = FakeData.CheckedIban("NL", "TEST0000000001");

    private readonly GuardRepository _repository;

    public DataGuardTests(GuardRepository repository)
    {
        _repository = repository;
        _repository.Reset();
    }

    [Theory]
    [InlineData("export.csv")]
    [InlineData("tests/NetWorth.Tests/export.csv")]
    [InlineData("src/NetWorth.App/export.csv")]
    [InlineData("docs/decisions/export.csv")]
    [InlineData("statement.pdf")]
    [InlineData("accounts.xlsx")]
    [InlineData("accounts.xls")]
    [InlineData("tests/export.zip")]
    [InlineData("export.7z")]
    [InlineData("networth.db")]
    [InlineData("src/networth.db-wal")]
    [InlineData("networth.sqlite")]
    [InlineData("networth.bak")]
    [InlineData("statement.xml")]
    [InlineData("statement.sta")]
    [InlineData("tests/export.json")]
    [InlineData("tests/NetWorth.Tests/TestData/export.csv")]
    [InlineData("notes.txt")]
    [InlineData("screenshot.png")]
    public void GitIgnore_DataFile_CannotBeAddedWithoutForce(string path)
    {
        var (exitCode, output) = _repository.Git("check-ignore", "--no-index", "--quiet", path);

        Assert.True(exitCode == 0, output);
    }

    [Fact]
    public void GitIgnore_EveryFileInThisRepository_IsAllowed()
    {
        using var temp = new TempFolder();

        var (exitCode, output) = temp.Run(OfflineTests.RepositoryRoot(), "git", "ls-files", "--cached", "--ignored", "--exclude-per-directory=.gitignore");

        Assert.Equal(0, exitCode);
        Assert.Equal("", output);
    }

    [Fact]
    public void Hooks_InThisRepository_MayBeRun()
    {
        using var temp = new TempFolder();

        var (_, output) = temp.Run(OfflineTests.RepositoryRoot(), "git", "ls-files", "--stage", ".githooks");

        var files = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, files.Length);
        Assert.All(files, file => Assert.StartsWith("100755 ", file, StringComparison.Ordinal));
    }

    public static TheoryData<string, string, string> Refused()
    {
        var german = FakeData.CheckedIban("DE", "000000000000000001");
        // The lowercase AE value of the merge-message test, at the edges of the 40-character hash
        // exemption: too long, or with a letter or underscore inside the word, so it stays in the check.
        var ae = FakeData.CheckedIban("AE", "0000000000000000001").ToLowerInvariant();
        var grouped = string.Join(' ', Iban.Chunk(4).Select(part => new string(part)));
        var row = Row();
        var semicolonRow = row.Replace(',', ';');
        var codeRow = row.Replace("\"", "\\\"", StringComparison.Ordinal);
        var datedRow = $"2026-01-31,{string.Join(",", Enumerable.Range(1, 10))}";
        return new()
        {
            { "tests/export.csv", "made up", "not on the list" },
            { "tests/NetWorth.Tests/TestData/export.csv", "made up", "not on the list" },
            { "statement.pdf", "made up", "not on the list" },
            { "accounts.xlsx", "made up", "not on the list" },
            { "export.zip", "made up", "not on the list" },
            { "src/networth.db", "made up", "not on the list" },
            { "my export.bak", "made up", "not on the list" },
            { "tests/A.cs", $"var account = \"{Iban}\";", "a real IBAN" },
            { "tests/A.cs", $"// paid to {grouped} yesterday", "a real IBAN" },
            { "tests/A.cs", $"// {Iban.ToLowerInvariant()}", "a real IBAN" },
            { "tests/A.cs", $"// {german}", "a real IBAN" },
            { "tests/A.cs", $"// {ae.PadRight(41, 'a')}", "a real IBAN" },
            { "tests/A.cs", $"// g{ae.PadRight(39, 'a')}", "a real IBAN" },
            { "tests/A.cs", $"// {ae.PadRight(39, 'a')}_", "a real IBAN" },
            { "tests/A.cs", $"++ {Iban}", "a real IBAN" },
            // No-break spaces, then narrow ones, as text copied from a page or a PDF holds.
            { "tests/A.cs", $"// {grouped.Replace(' ', '\u00a0')}", "a real IBAN" },
            { "tests/A.cs", $"// {grouped.Replace(' ', '\u202f')}", "a real IBAN" },
            { "docs/decisions/a.md", row, "a row of a data file" },
            { "docs/decisions/a.md", semicolonRow, "a row of a data file" },
            { "docs/decisions/a.md", datedRow, "a row of a data file" },
            { "tests/A.cs", $"var line = \"{codeRow}\";", "a row of a data file" },
            { $"docs/decisions/{Iban}.md", "made up", "a file name): holds a real IBAN" },
            { $"docs/decisions/{grouped.Replace(' ', '\u00a0')}.md", "made up", "a file name): holds a real IBAN" },
            { "tests/A.cs", "a\0b", "binary file" },
        };
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void Commit_WithData_IsRefusedAndShowsNoValue(string path, string content, string reason)
    {
        _repository.Add(path, content);

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains(reason, output, StringComparison.Ordinal);
        Assert.DoesNotContain("TEST000", output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\u00a0")]
    [InlineData("  ")]
    [InlineData(" \u2013 ")]
    public void Commit_DataFileWithANumberInItsName_PrintsNoNumber(string separator)
    {
        var name = string.Join(separator, Iban.Chunk(4).Select(part => new string(part)));
        _repository.Add($"export_{name}.csv", "made up");

        var (_, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.Contains("#########.csv: not on the list", output, StringComparison.Ordinal);
        Assert.DoesNotContain("0000", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_DataFileThatAListInASubfolderAllows_IsRefused()
    {
        _repository.Write("tests/.gitignore", "!*.csv");
        _repository.Write("tests/export.csv", "made up");
        _repository.Git("add", "--all");

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("tests/export.csv: not on the list", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_NamedTestCsvWithARowAndARealIban_IsRefusedByTheIbanRuleOnly()
    {
        _repository.Add("tests/NetWorth.Tests/TestData/rabobank.csv", Row(Iban));

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("a real IBAN", output, StringComparison.Ordinal);
        Assert.DoesNotContain("a row of a data file", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_NamedTestCsvsWithMadeUpRows_Pass()
    {
        foreach (var name in new[]
                 {
                     "rabobank.csv", "trade-republic.csv", "rabobank-english.csv",
                     "rabobank-windows-1252.csv", "rabobank-two-accounts.csv", "rabobank-lone-quote.csv",
                 })
        {
            var path = Path.Combine(OfflineTests.RepositoryRoot(), "tests", "NetWorth.Tests", "TestData", name);
            _repository.AddBytes($"tests/NetWorth.Tests/TestData/{name}", File.ReadAllBytes(path));
        }

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.True(exitCode == 0, output);
    }

    [Fact]
    public void Commit_CsvThatAGlobLineAllows_IsStillRefusedAsARow()
    {
        var list = File.ReadAllText(Path.Combine(OfflineTests.RepositoryRoot(), ".gitignore"));
        _repository.Write(".gitignore", list + "!/tests/**/*.csv\n");
        _repository.Write("tests/NetWorth.Tests/TestData/export.csv", Row());
        _repository.Git("add", "--all");

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("a row of a data file", output, StringComparison.Ordinal);
        Assert.DoesNotContain("not on the list", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_AppIconAtItsExactPath_Passes()
    {
        _repository.AddBytes(IconPath, AppIcon());

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.True(exitCode == 0, output);
    }

    [Theory]
    [InlineData("src/NetWorth.App/other.ico")]
    [InlineData("docs/logo.ico")]
    public void Commit_AppIconAtAnotherPath_IsRefused(string path)
    {
        _repository.AddBytes(path, AppIcon());

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("not on the list", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_AppIconWithOtherContent_IsRefused()
    {
        _repository.AddBytes(IconPath, ChangedAppIcon());

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("not the app icon this check knows", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_AppIconThatAGlobLineAllows_IsStillRefusedAsBinary()
    {
        var list = File.ReadAllText(Path.Combine(OfflineTests.RepositoryRoot(), ".gitignore"));
        _repository.Write(".gitignore", list + "!/src/**/*.ico\n");
        _repository.AddBytes("src/NetWorth.App/other.ico", AppIcon());
        _repository.Git("add", "--all");

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("binary file", output, StringComparison.Ordinal);
    }

    private const string IconPath = "src/NetWorth.App/logo.ico";

    private static byte[] AppIcon() => File.ReadAllBytes(Path.Combine(OfflineTests.RepositoryRoot(), "src", "NetWorth.App", "logo.ico"));

    private static byte[] ChangedAppIcon()
    {
        var changed = AppIcon();
        changed[^1] ^= 0xFF;
        return changed;
    }

    public static TheoryData<string, string> Allowed()
    {
        // The number whose right check digits would be 97: 00 then also passes mod 97.
        var fake = Enumerable.Range(1, 2000).First(number => FakeData.CheckDigits("NL", FakeData.Account(number)[4..]) == 97);
        return new()
        {
            { "tests/A.cs", $"var account = \"{FakeData.Account(1)}\";" },
            { "tests/A.cs", $"var account = \"{FakeData.Account(fake)}\";" },
            { "tests/A.cs", "// Text at 20 px is 1,0 mm, and it is 24 px in 2026." },
            { "tests/A.cs", "var days = new[] { \"2026-01-31\", \"b\", \"c\", \"d\", \"e\", \"f\", \"g\", \"h\", \"i\", \"j\" };" },
            // A commit hash of 40 characters that holds the pattern of an IBAN with right check digits.
            { ".github/workflows/ci.yml", $"        uses: some/action@{FakeData.CheckedIban("BE", "000000000001").ToLowerInvariant().PadRight(40, 'a')} # v1" },
            { "tests/packages.lock.json", $"      \"contentHash\": \"{Iban}\"" },
        };
    }

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Commit_WithoutData_Passes(string path, string content)
    {
        _repository.Add(path, content);

        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");

        Assert.True(exitCode == 0, output);
    }

    [Fact]
    public void Push_CleanCommits_Passes()
    {
        _repository.CommitUnchecked("src/A.cs", "// a");
        _repository.CommitUnchecked("src/B.cs", "// b");

        var (exitCode, output) = _repository.Push();

        Assert.True(exitCode == 0, output);
        Assert.Equal(0, _repository.CheckRange().ExitCode);
    }

    [Fact]
    public void Push_DataFileCommittedPastTheHook_IsRefusedByHookAndCi()
    {
        _repository.CommitUnchecked("export.csv", "made up");

        AssertRefused("export.csv: not on the list");
    }

    [Fact]
    public void Push_AppIconWithOtherContentCommittedPastTheHook_IsRefusedByHookAndCi()
    {
        _repository.AddBytes(IconPath, ChangedAppIcon());
        var (exitCode, output) = _repository.Git("commit", "--quiet", "--no-verify", "--message=Add");
        Assert.True(exitCode == 0, output);

        AssertRefused("not the app icon this check knows");
    }

    [Fact]
    public void Push_NewAppIconWithItsHashInOneCommit_Passes()
    {
        var changed = ChangedAppIcon();
        _repository.AddBytes(IconPath, changed);
        // The range half reads the hash from each commit's own copy of the script, so a new icon
        // and its new hash must travel in one commit.
        var hash = Convert.ToHexString(SHA256.HashData(changed)).ToLowerInvariant();
        var script = File.ReadAllText(Path.Combine(OfflineTests.RepositoryRoot(), ".githooks", "check"));
        _repository.Write(".githooks/check", Regex.Replace(script, "(?m)^icon_sha256=\"[0-9a-f]+\"", $"icon_sha256=\"{hash}\""));
        var (addExit, addOutput) = _repository.Git("add", "--", ".githooks/check");
        Assert.True(addExit == 0, addOutput);
        var (exitCode, output) = _repository.Git("commit", "--quiet", "--message=Add");
        Assert.True(exitCode == 0, output);

        Assert.Equal(0, _repository.Push().ExitCode);
        Assert.Equal(0, _repository.CheckRange().ExitCode);
    }

    [Fact]
    public void Push_DataFileRemovedInALaterCommit_IsRefused()
    {
        _repository.CommitUnchecked("export.csv", "made up");
        _repository.Git("rm", "--quiet", "export.csv");
        _repository.Git("commit", "--quiet", "--no-verify", "--message=Remove");

        AssertRefused("export.csv: not on the list");
    }

    [Fact]
    public void Push_IbanInACommitMessage_IsRefused()
    {
        _repository.CommitUnchecked("src/A.cs", "// a", message: $"Fix the import of {Iban}");

        AssertRefused("(commit message): a real IBAN");
    }

    [Fact]
    public void Push_CommitHashesInAMergeMessage_Pass()
    {
        // GitHub writes "Merge {sha} into {sha}" when it updates a branch. A hash is a word of 40
        // hexadecimal characters and can hold the pattern of an IBAN with right check digits.
        var hash = FakeData.CheckedIban("AE", "0000000000000000001").ToLowerInvariant().PadRight(40, 'a');
        _repository.CommitUnchecked("src/A.cs", "// a", message: $"Merge {hash} into {hash}");

        var (exitCode, output) = _repository.Push();

        Assert.True(exitCode == 0, output);
        Assert.Equal(0, _repository.CheckRange().ExitCode);
    }

    [Fact]
    public void Push_DataFileThatComesInThroughAMerge_IsRefused()
    {
        _repository.Git("checkout", "--quiet", "-B", "side");
        _repository.CommitUnchecked("src/A.cs", "// a");
        _repository.Git("checkout", "--quiet", "main");
        _repository.CommitUnchecked("src/B.cs", "// b");
        _repository.Git("merge", "--quiet", "--no-commit", "side");
        // The file is in the merge commit only, in neither side.
        _repository.CommitUnchecked("export.csv", "made up", message: "Merge side");

        AssertRefused("export.csv: not on the list");
    }

    [Fact]
    public void Check_CommitItCannotRead_Fails()
    {
        var (exitCode, output) = _repository.Git("-c", "alias.check=!.githooks/check", "check", "range", "no-such-commit..HEAD");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("could not run", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_OfAFreshClone_TurnsTheHooksOn()
    {
        using var temp = new TempFolder();
        GuardRepository.CopyGuard(temp);
        var clone = temp.PathTo("work");
        foreach (var file in new[] { "Directory.Build.props", "Directory.Packages.props", "src/NetWorth.Lib/NetWorth.Lib.csproj" })
        {
            temp.Write($"work/{file}", File.ReadAllText(Path.Combine(OfflineTests.RepositoryRoot(), file)));
        }

        temp.Run(clone, "git", "init", "--quiet");

        var (exitCode, output) = temp.Run(clone, "dotnet", "msbuild", "src/NetWorth.Lib/NetWorth.Lib.csproj", "-target:UseGitHooks", "-nodeReuse:false", "-nologo");

        Assert.True(exitCode == 0, output);
        Assert.Equal(".githooks", temp.Run(clone, "git", "config", "core.hooksPath").Output.Trim());
        temp.Write("work/export.csv", "made up");
        temp.Run(clone, "git", "add", "--force", "export.csv");
        Assert.NotEqual(0, temp.Run(clone, "git", "commit", "--quiet", "--message=Add").ExitCode);
    }

    private static string Row(string first = "1") => string.Join(",", Enumerable.Range(2, 9).Select(field => $"\"{field}\"").Prepend($"\"{first}\""));

    private void AssertRefused(string reason)
    {
        foreach (var (exitCode, output) in new[] { _repository.Push(), _repository.CheckRange() })
        {
            Assert.NotEqual(0, exitCode);
            Assert.Contains(reason, output, StringComparison.Ordinal);
        }
    }
}
