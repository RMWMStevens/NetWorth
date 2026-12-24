namespace NetWorth.Lib;

/// <summary>Why a payment has its category: the step of the order that gave it.</summary>
public enum CategoryWhy
{
    OwnTransfer,
    Manual,
    RuleCreditorId,
    RuleIban,
    RuleName,
    RuleKeyword,
}
