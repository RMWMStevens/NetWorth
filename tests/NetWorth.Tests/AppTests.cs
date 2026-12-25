using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;
using AppClass = NetWorth.App.App;

namespace NetWorth.Tests;

/// <summary>The choice of start window, and the text an error gets.</summary>
public sealed class AppTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Texts _texts = Texts.For(Language.English);

    public void Dispose() => _temp.Dispose();

    private Vault NewVault() => FileVault.At(_temp.PathTo("data"), new FakeKeyProtector());

    [Fact]
    public void ChooseStart_WithoutADatabase_PicksTheFirstRunWindow()
    {
        var choice = AppClass.ChooseStart(NewVault(), _texts);

        Assert.Equal(AppClass.StartWindow.FirstRun, choice.Window);
        Assert.Null(choice.Session);
    }

    [Fact]
    public void ChooseStart_WithADatabaseThatOpens_PicksTheMainWindow()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());

        var choice = AppClass.ChooseStart(vault, _texts);

        Assert.Equal(AppClass.StartWindow.Main, choice.Window);
        Assert.NotNull(choice.Session);
        choice.Session.Dispose();
    }

    [Fact]
    public void ChooseStart_WithoutTheWindowsKeyFile_PicksTheUnlockWindow()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        // A new PC: the database and key.recovery come along, key.dpapi does not.
        File.Delete(_temp.PathTo("data/key.dpapi"));

        var choice = AppClass.ChooseStart(vault, _texts);

        Assert.Equal(AppClass.StartWindow.Unlock, choice.Window);
        Assert.Null(choice.Session);
    }

    [Fact]
    public void ChooseStart_WithAStrandedAside_PutsTheSetBack()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        // A crash during a restore, after the old set moved aside: only the aside files are there.
        File.Move(_temp.PathTo("data/networth.db"), _temp.PathTo("data/networth.db.old-abc123"));
        File.Move(_temp.PathTo("data/key.dpapi"), _temp.PathTo("data/key.dpapi.old-abc123"));
        File.Move(_temp.PathTo("data/key.recovery"), _temp.PathTo("data/key.recovery.old-abc123"));

        var choice = AppClass.ChooseStart(vault, _texts);

        Assert.Equal(AppClass.StartWindow.Main, choice.Window);
        Assert.NotNull(choice.Session);
        choice.Session.Dispose();
        Assert.True(File.Exists(_temp.PathTo("data/networth.db")));
        Assert.True(File.Exists(_temp.PathTo("data/key.dpapi")));
        Assert.True(File.Exists(_temp.PathTo("data/key.recovery")));
    }

    [Fact]
    public void ChooseStart_WithADamagedDatabase_PicksTheFailedWindowWithTheMessage()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        // Damage the schema page: opening fails with a database error, not a key error.
        var path = _temp.PathTo("data/networth.db");
        var bytes = File.ReadAllBytes(path);
        for (var index = 200; index < 4096 && index < bytes.Length; index++)
        {
            bytes[index] ^= 0xFF;
        }

        File.WriteAllBytes(path, bytes);

        var choice = AppClass.ChooseStart(vault, _texts);

        Assert.Equal(AppClass.StartWindow.Failed, choice.Window);
        Assert.Null(choice.Session);
        Assert.NotNull(choice.Error);
    }

    [Fact]
    public void ErrorText_KnownCases_AreTranslated()
    {
        var dutch = Texts.For(Language.Dutch);

        Assert.Equal(dutch.NotABackup, ErrorText.For(dutch, new KnownErrorException(ErrorKind.NotABackup, "raw")));
        Assert.Equal(dutch.DatabaseExists, ErrorText.For(dutch, new KnownErrorException(ErrorKind.DatabaseExists, "raw")));
        Assert.Equal(dutch.DatabaseNewerThanApp, ErrorText.For(dutch, new KnownErrorException(ErrorKind.DatabaseNewerThanApp, "raw")));
        Assert.Equal(dutch.InsideGitFolder, ErrorText.For(dutch, new KnownErrorException(ErrorKind.InsideGitFolder, "raw")));
        Assert.Equal(dutch.InsideStackFolder, ErrorText.For(dutch, new KnownErrorException(ErrorKind.InsideStackFolder, "raw")));
        Assert.Equal(dutch.NotARabobankCsv, ErrorText.For(dutch, new KnownErrorException(ErrorKind.NotARabobankCsv, "raw")));
        Assert.Equal(dutch.WrongKey, ErrorText.For(dutch, new WrongRecoveryKeyException("raw")));
    }

    [Fact]
    public void ErrorText_MissingColumnsWithoutItems_CountsZero()
    {
        var dutch = Texts.For(Language.Dutch);

        var text = ErrorText.For(dutch, new KnownErrorException(ErrorKind.MissingColumns, "raw"));

        Assert.Equal(string.Format(dutch.MissingColumns, 0), text);
    }

    [Fact]
    public void ErrorText_UnknownCase_PutsTheRawMessageUnderATranslatedFirstLine()
    {
        var dutch = Texts.For(Language.Dutch);

        var text = ErrorText.For(dutch, new IOException("disk full"));

        Assert.StartsWith(dutch.ErrorUnexpected, text);
        Assert.Contains("disk full", text);
    }
}
