using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The import table row: what a screen reader reads for it, in both languages.</summary>
public sealed class ImportTableRowTests
{
    [Fact]
    public void AutomationName_InDutch_UsesTheDutchWordsAndTheOwner()
    {
        var texts = Texts.For(Language.Dutch);
        var row = new ImportTableRow(() => texts)
        {
            FileName = "rabobank.csv",
            AccountName = "Rabobank ··0001",
            OwnerName = texts.OwnerMe,
            PeriodText = "2 jan - 31 jan",
            New = 5,
            Known = 3,
            BalanceText = texts.AddsUpAllRows,
            Kind = ImportTableRow.BalanceKind.Ok,
        };

        Assert.Equal(
            $"rabobank.csv, Rabobank ··0001, {texts.OwnerMe}, 2 jan - 31 jan, 5 {texts.NewColumn}, 3 {texts.KnownColumn}, {texts.AddsUpAllRows}",
            row.AutomationName);
        Assert.DoesNotContain(" new,", row.AutomationName, StringComparison.Ordinal);
        Assert.DoesNotContain(" known", row.AutomationName, StringComparison.Ordinal);
    }

    [Fact]
    public void AutomationName_WithoutAnOwnerOrPeriod_LeavesThemOut()
    {
        var texts = Texts.For(Language.English);
        var row = new ImportTableRow(() => texts)
        {
            FileName = "rabobank.csv",
            AccountName = "Rabobank ··0001",
            New = 5,
            Known = 0,
            BalanceText = texts.AddsUpAllRows,
            Kind = ImportTableRow.BalanceKind.Ok,
        };

        Assert.Equal($"rabobank.csv, Rabobank ··0001, 5 {texts.NewColumn}, 0 {texts.KnownColumn}, {texts.AddsUpAllRows}", row.AutomationName);
    }

    [Fact]
    public void NoPaymentsSaved_RaisesTheAutomationName()
    {
        var texts = Texts.For(Language.English);
        var row = new ImportTableRow(() => texts)
        {
            FileName = "rabobank.csv",
            AccountName = "Rabobank ··0001",
            New = 5,
            Known = 0,
            BalanceText = texts.AddsUpAllRows,
            Kind = ImportTableRow.BalanceKind.Ok,
        };
        var raised = new List<string>();
        row.PropertyChanged += (_, args) => raised.Add(args.PropertyName!);
        var before = row.AutomationName;

        row.NoPaymentsSaved = true;

        Assert.Contains(nameof(ImportTableRow.AutomationName), raised);
        Assert.NotEqual(before, row.AutomationName);
        Assert.Contains("-", row.AutomationName, StringComparison.Ordinal);
    }
}
