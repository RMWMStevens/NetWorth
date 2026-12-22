using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>The queries of an open session, through the real encrypted database.</summary>
public sealed class VaultSessionTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();

    public void Dispose() => _temp.Dispose();

    private Vault NewVault() => new(_temp.PathTo("data"), _protector);

    [Fact]
    public void AddMetaValue_ThenFindMetaValue_ReadsBackWhatWasWritten()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();

        // Quotes in the key and the value: they go in as parameters, never glued into the SQL text.
        session.AddMetaValue(new MetaValue { Key = "mark's", Value = "Jane \"Example\" O'Brien" });

        Assert.Equal("Jane \"Example\" O'Brien", session.FindMetaValue("mark's")?.Value);
    }

    [Fact]
    public void FindMetaValue_WithoutAMatch_ReturnsNull()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();

        Assert.Null(session.FindMetaValue("missing"));
    }
}
