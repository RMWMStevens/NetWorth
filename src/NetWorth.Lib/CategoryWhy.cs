namespace NetWorth.Lib;

/// <summary>Why a payment has its category: the step of the order that gave it.</summary>
public enum CategoryWhy
{
    OwnTransfer,
    Manual,
    Saved,
    RuleCreditorId,
    RuleIban,
    RuleName,
    RuleKeyword,

    /// <summary>Guessed by <see cref="CategoryClassifier"/>; nobody has confirmed it.</summary>
    Suggested,
}
