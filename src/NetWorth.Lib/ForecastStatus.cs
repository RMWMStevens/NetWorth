namespace NetWorth.Lib;

/// <summary>Whether there is a forecast, and when not, why.</summary>
public enum ForecastStatus
{
    Ready,
    NoSalary,
    DataTooOld,
}
