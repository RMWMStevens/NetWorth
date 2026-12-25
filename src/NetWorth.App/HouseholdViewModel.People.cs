using System.Globalization;
using NetWorth.DAL;

namespace NetWorth.App;

/// <summary>The panels of the Household screen about the two people and the last backup.</summary>
public sealed partial class HouseholdViewModel
{
    private string _myName = "";
    private string _partnerName = "";
    private DateOnly? _lastBackup;
    private string? _peopleError;

    /// <summary>Raised after the names were saved, with null for a name left empty.</summary>
    public event Action<string?, string?>? NamesChanged;

    public string MyName
    {
        get => _myName;
        set
        {
            _myName = value ?? "";
            Changed(nameof(MyName));
        }
    }

    public string PartnerName
    {
        get => _partnerName;
        set
        {
            _partnerName = value ?? "";
            Changed(nameof(PartnerName));
        }
    }

    public string? PeopleError
    {
        get => _peopleError;
        private set
        {
            _peopleError = value;
            Changed(nameof(PeopleError));
            Changed(nameof(HasPeopleError));
        }
    }

    public bool HasPeopleError => PeopleError is not null;

    public string LastBackupText => _lastBackup is { } date
        ? string.Format(Texts.LastBackup, date.ToString("d MMMM yyyy", CultureInfo.CurrentCulture))
        : Texts.NoBackupYet;

    /// <summary>Saves the two names; a blank one brings the usual word back.</summary>
    public void SaveNames()
    {
        PeopleError = null;
        if (_session() is not { } session)
            return;

        var me = Given(_myName);
        var partner = Given(_partnerName);
        try
        {
            using var transaction = session.BeginTransaction();
            session.SetMetaValue(SettingKeys.MyName, me);
            session.SetMetaValue(SettingKeys.PartnerName, partner);
            transaction.Commit();
        }
        catch (Exception error)
        {
            PeopleError = ErrorText.For(Texts, error);
            return;
        }

        MyName = me ?? "";
        PartnerName = partner ?? "";
        NamesChanged?.Invoke(me, partner);
    }

    /// <summary>Reads the date of the last backup again, after one was made.</summary>
    public void ReadLastBackup()
    {
        try
        {
            _lastBackup = _session()?.FindMetaValue(SettingKeys.LastBackup) is { } found
                ? DateOnly.ParseExact(found.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                : null;
        }
        catch (Exception error)
        {
            _lastBackup = null;
            PeopleError = ErrorText.For(Texts, error);
        }

        Changed(nameof(LastBackupText));
    }

    private void ReadPeople()
    {
        PeopleError = null;
        try
        {
            var session = _session();
            MyName = session?.FindMetaValue(SettingKeys.MyName)?.Value ?? "";
            PartnerName = session?.FindMetaValue(SettingKeys.PartnerName)?.Value ?? "";
        }
        catch (Exception error)
        {
            MyName = "";
            PartnerName = "";
            PeopleError = ErrorText.For(Texts, error);
        }

        ReadLastBackup();
    }

    private static string? Given(string name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();
}
