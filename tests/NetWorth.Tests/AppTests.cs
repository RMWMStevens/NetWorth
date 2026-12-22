using NetWorth.DAL;
using AppClass = NetWorth.App.App;

namespace NetWorth.Tests;

/// <summary>The choice of start window: first run, main, or unlock with the paper key.</summary>
public sealed class AppTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private Vault NewVault() => new(_temp.PathTo("data"), new FakeKeyProtector());

    [Fact]
    public void ChooseStart_WithoutADatabase_PicksTheFirstRunWindow()
    {
        var choice = AppClass.ChooseStart(NewVault());

        Assert.Equal(AppClass.StartWindow.FirstRun, choice.Window);
        Assert.Null(choice.Session);
    }

    [Fact]
    public void ChooseStart_WithADatabaseThatOpens_PicksTheMainWindow()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());

        var choice = AppClass.ChooseStart(vault);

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

        var choice = AppClass.ChooseStart(vault);

        Assert.Equal(AppClass.StartWindow.Unlock, choice.Window);
        Assert.Null(choice.Session);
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

        var choice = AppClass.ChooseStart(vault);

        Assert.Equal(AppClass.StartWindow.Failed, choice.Window);
        Assert.Null(choice.Session);
        Assert.NotNull(choice.Error);
    }
}
