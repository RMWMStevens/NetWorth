using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

public sealed class VaultViewModelTests : IDisposable
{
    private const string Marker = "Jane Example payday marker";

    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private readonly Texts _texts = Texts.For(Language.English);

    public void Dispose() => _temp.Dispose();

    private Vault NewVault() => new(_temp.PathTo("data"), _protector);

    [Fact]
    public void Continue_WithoutConfirmation_DoesNotOpen()
    {
        var model = new VaultViewModel(NewVault(), _texts, VaultMode.FirstRun);
        model.Create();

        model.Continue();

        Assert.Null(model.Session);
        Assert.False(File.Exists(_temp.PathTo("data/networth.db")));
    }

    [Fact]
    public void Create_WithoutContinue_LeavesNoDatabaseBehind()
    {
        var model = new VaultViewModel(NewVault(), _texts, VaultMode.FirstRun);

        model.Create();

        Assert.True(model.IsKeyShown);
        Assert.NotNull(model.RecoveryKeyText);
        Assert.Null(model.Session);
        Assert.False(File.Exists(_temp.PathTo("data/networth.db")));
        Assert.False(File.Exists(_temp.PathTo("data/key.dpapi")));
        Assert.False(File.Exists(_temp.PathTo("data/key.recovery")));
    }

    [Fact]
    public void Create_ThenConfirm_ThenContinue_ShowsTheKeyAndOpens()
    {
        var model = new VaultViewModel(NewVault(), _texts, VaultMode.FirstRun);
        Assert.True(model.IsFirstRun);

        model.Create();

        Assert.True(model.IsKeyShown);
        Assert.NotNull(model.RecoveryKeyText);
        model.WrittenDown = true;
        model.Continue();
        Assert.NotNull(model.Session);
        Assert.True(File.Exists(_temp.PathTo("data/networth.db")));
        model.Session.Dispose();
    }

    [Fact]
    public void Unlock_WrongKey_ShowsTheErrorAndOpensNothing()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        var model = new VaultViewModel(vault, _texts, VaultMode.Unlock);
        model.KeyInput = RecoveryKey.Generate().ToString();

        model.Unlock();

        Assert.Null(model.Session);
        Assert.Equal(_texts.WrongKey, model.Error);
    }

    [Fact]
    public void Unlock_CorrectKey_Opens()
    {
        var vault = NewVault();
        var key = RecoveryKey.Generate();
        vault.Create(key);
        var model = new VaultViewModel(vault, _texts, VaultMode.Unlock);
        model.KeyInput = key.ToString();

        model.Unlock();

        Assert.NotNull(model.Session);
        model.Session.Dispose();
    }

    [Fact]
    public void Restore_WrongKey_DoesNotCloseTheSessionAndShowsTheError()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        var backup = vault.Backup(_temp.PathTo("backups"));
        var closed = false;
        var model = new VaultViewModel(vault, _texts, VaultMode.Restore, backup, () => closed = true);
        model.KeyInput = RecoveryKey.Generate().ToString();

        model.Restore();

        Assert.False(closed);
        Assert.Null(model.Session);
        Assert.Equal(_texts.WrongKey, model.Error);
    }

    [Fact]
    public void Restore_CorrectKey_ClosesTheSessionReplacesAndOpens()
    {
        var vault = NewVault();
        var key = RecoveryKey.Generate();
        vault.Create(key);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.MetaValues.Add(new MetaValue { Key = "mark", Value = Marker });
            session.SaveChanges();
        }

        var backup = vault.Backup(_temp.PathTo("backups"));
        var closed = false;
        var model = new VaultViewModel(vault, _texts, VaultMode.Restore, backup, () => closed = true);
        model.KeyInput = key.ToString();

        model.Restore();

        Assert.True(closed);
        Assert.NotNull(model.Session);
        Assert.Equal(Marker, model.Session.MetaValues.Single(value => value.Key == "mark").Value);
        model.Session.Dispose();
    }

    [Fact]
    public void UseBackup_AfterAnError_ClearsTheErrorAndSwitchesToRestore()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        var model = new VaultViewModel(vault, _texts, VaultMode.Unlock);
        model.KeyInput = RecoveryKey.Generate().ToString();
        model.Unlock();
        Assert.NotNull(model.Error);

        model.UseBackup(_temp.PathTo("backups/some.bak"));

        Assert.Null(model.Error);
        Assert.Equal(VaultMode.Restore, model.Mode);
    }

    [Fact]
    public void Cancel_InARestoreThatStartedAtFirstRun_GoesBackInsteadOfClosing()
    {
        var model = new VaultViewModel(NewVault(), _texts, VaultMode.FirstRun);
        model.UseBackup(_temp.PathTo("backups/some.bak"));

        var close = model.Cancel();

        Assert.False(close);
        Assert.Equal(VaultMode.FirstRun, model.Mode);
        Assert.Null(model.Error);
    }

    [Fact]
    public void Cancel_FromARestoreThatStartedAtFailed_ShowsTheInitialErrorAgain()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        var model = new VaultViewModel(vault, _texts, VaultMode.Failed, initialError: "the cause");

        model.UseBackup(_temp.PathTo("backups/some.bak"));
        Assert.Null(model.Error);

        var close = model.Cancel();

        Assert.False(close);
        Assert.Equal(VaultMode.Failed, model.Mode);
        Assert.Equal("the cause", model.Error);
    }

    [Fact]
    public void Cancel_InARestoreThatStartedThere_ClosesTheWindow()
    {
        var model = new VaultViewModel(NewVault(), _texts, VaultMode.Restore, _temp.PathTo("backups/some.bak"));

        Assert.True(model.Cancel());
    }
}
