using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Import screen logic: preview, error texts that show no row, the report, the language switch.</summary>
public sealed class ImportViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private Language _language = Language.English;
    private VaultSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session
    {
        get
        {
            if (_session is null)
            {
                var vault = new Vault(_temp.PathTo("data"), _protector);
                vault.Create(RecoveryKey.Generate());
                _session = vault.OpenWithWindowsKey();
            }

            return _session;
        }
    }

    private ImportViewModel NewModel() => new(() => Session, () => Texts.For(_language));

    private string CopyOf(string name)
    {
        var target = _temp.PathTo(name);
        File.Copy(TestFiles.PathOf(name), target);
        return target;
    }

    private string UnknownFile()
    {
        var path = _temp.PathTo("unknown.csv");
        File.WriteAllText(path, "First,Second\nVoorbeeldregel,1\n");
        return path;
    }

    [Fact]
    public void UseFiles_DutchFile_ShowsOneNewAccountWithFiveRows()
    {
        var model = NewModel();

        model.UseFiles([CopyOf("rabobank.csv")]);

        Assert.Null(model.Error);
        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);
        Assert.Equal(5, preview.Rows);
        Assert.Equal("NL00TEST0000000001", preview.Account.Iban);
        Assert.Equal(["rabobank.csv"], model.FileNames);
        Assert.True(model.CanImport);
    }

    [Fact]
    public void UseFiles_UnknownHeader_ShowsTheFileNameAndTheErrorAndNoRow()
    {
        var model = NewModel();

        model.UseFiles([UnknownFile()]);

        Assert.NotNull(model.Error);
        Assert.Contains("unknown.csv", model.Error, StringComparison.Ordinal);
        Assert.Contains("misses these standard columns", model.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Voorbeeldregel", model.Error, StringComparison.Ordinal);
        Assert.False(model.CanImport);
    }

    [Fact]
    public void UseFiles_AfterAGoodPick_ARefusedPickClearsTheEarlierOne()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        Assert.True(model.CanImport);

        model.UseFiles([UnknownFile()]);

        Assert.NotNull(model.Error);
        Assert.False(model.CanImport);
        Assert.Empty(model.FileNames);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void UseFiles_PathInsideAGitFolder_ShowsTheError()
    {
        var model = NewModel();
        var folder = _temp.PathTo("repo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: elsewhere");
        var path = Path.Combine(folder, "rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);

        model.UseFiles([path]);

        Assert.NotNull(model.Error);
        Assert.Contains("git", model.Error, StringComparison.Ordinal);
        Assert.False(model.CanImport);
    }

    [Fact]
    public void Import_AfterUseFiles_ImportsAndReports()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);

        model.Import();

        Assert.Null(model.Error);
        Assert.NotNull(model.Report);
        Assert.Contains("5 imported, 0 already there", model.Report, StringComparison.Ordinal);
        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, Session.ListTransactions(account.Id).Count);
        Assert.False(model.CanImport);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void Import_WithABalanceGap_ReportsTheDate()
    {
        var model = NewModel();
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("+832,33", "+800,00", StringComparison.Ordinal));
        model.UseFiles([changed]);

        model.Import();

        Assert.NotNull(model.Report);
        Assert.Contains("10-01-2026", model.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Import_WithAnEarlierFailedFile_KeepsEachFilesOwnError()
    {
        var model = NewModel();
        var bad = CopyOf("rabobank-two-accounts.csv");
        var good = CopyOf("rabobank.csv");
        model.UseFiles([bad, good]);
        // The first file becomes unreadable after the preview, so only the import itself fails on it.
        File.Delete(bad);

        model.Import();

        Assert.Null(model.Error);
        Assert.NotNull(model.Report);
        Assert.Contains("rabobank-two-accounts.csv: NetWorth cannot do that.", model.Report, StringComparison.Ordinal);
        Assert.Contains("5 imported, 0 already there", model.Report, StringComparison.Ordinal);
        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, Session.ListTransactions(account.Id).Count);
    }

    [Fact]
    public void RefreshTexts_AfterALanguageSwitch_RebuildsEveryText()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        var english = model.Accounts[0].Summary;

        _language = Language.Dutch;
        model.RefreshTexts();

        Assert.Contains("rijen", model.Accounts[0].Summary, StringComparison.Ordinal);
        Assert.NotEqual(english, model.Accounts[0].Summary);
        Assert.Equal("Eigenaar", model.Accounts[0].Texts.OwnerLabel);
    }
}
