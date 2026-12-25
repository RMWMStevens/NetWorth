using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// Draws every screen of the real window, with made-up data, to PNG files in the folder RENDER_TO.
/// Skipped when that is not set: it is for comparing the screens with their mockups.
/// </summary>
public sealed class RenderScreens
{
    private static readonly (string Payee, long Cents, int Day, Category? Category)[] Joint =
    [
        ("Hypotheek Voorbeeld", -146500, 1, Category.Housing),
        ("Energie Voorbeeld", -16800, 3, Category.Energy),
        ("Autoverzekering Voorbeeld", -6120, 2, Category.Insurance),
        ("Glasvezel Voorbeeld", -4750, 8, Category.Phone),
        ("Supermarkt Voorbeeld", -21340, 6, Category.Groceries),
        ("Versmarkt Voorbeeld", -18260, 14, Category.Groceries),
        ("Supermarkt Voorbeeld", -19730, 21, Category.Groceries),
        ("Benzine Voorbeeld", -7410, 11, Category.Transport),
    ];

    private static readonly (string Payee, long Cents, int Day, Category? Category)[] Own =
    [
        ("Werkgever Voorbeeld", 324000, 24, Category.Income),
        ("Zorgverzekering Voorbeeld", -16000, 2, Category.Insurance),
        ("Mobiel Voorbeeld", -1750, 12, Category.Phone),
        ("Sportschool Voorbeeld", -3250, 15, Category.Leisure),
        ("Pizzeria Voorbeeld", -5453, 7, Category.Leisure),
        ("Warenhuis Voorbeeld", -6100, 18, Category.Personal),
        ("Indexfonds Voorbeeld", -20000, 20, Category.Moved),
        ("Pizzeria Nieuw", -2350, 19, null),
    ];

    [AvaloniaFact]
    public void Render()
    {
        var folder = Environment.GetEnvironmentVariable("RENDER_TO");
        Assert.SkipWhen(folder is null, "RENDER_TO is not set");
        Directory.CreateDirectory(folder!);

        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        var session = MemoryDatabase.Open();
        Fill(session, temp, DateOnly.FromDateTime(DateTime.Now));

        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        var main = (MainViewModel)window.DataContext!;
        var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
        foreach (var (width, height) in new[] { (1920, 1080), (1360, 850) })
        {
            window.Width = width;
            window.Height = height;
            foreach (var screen in Enum.GetValues<Screen>())
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                Save(window, Path.Combine(folder!, $"{screen}-{width}.png"));
            }

            // One person goes back 100 months: bars stay apart and the charts label years.
            var filters = (FiltersViewModel)window.FindControl<FiltersView>("FiltersView")!.DataContext!;
            foreach (var screen in new[] { Screen.Overview, Screen.Spending })
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                filters.PersonIndex = 1;
                // Tall, so the charts further down the page are in the picture too.
                window.Height = 2200;
                Save(window, Path.Combine(folder!, $"{screen}-100-months-{width}.png"));
                window.Height = height;
                filters.PersonIndex = 0;
            }

            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            if (width == 1920)
            {
                // The pick is made once, at the first width: a known account, a new account whose
                // balance does not add up, two new accounts, a Trade Republic file and a file the
                // app cannot read.
                var mixed = temp.PathTo("rabobank-two-accounts.csv");
                var trade = temp.PathTo("trade-republic.csv");
                var gap = temp.PathTo("rabobank-gap.csv");
                var refused = temp.PathTo("old-2017.csv");
                File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), mixed, true);
                File.Copy(TestFiles.PathOf("trade-republic.csv"), trade, true);
                File.WriteAllText(gap, File.ReadAllText(TestFiles.PathOf("rabobank.csv"))
                    .Replace("NL00TEST0000000001", "NL00TEST0000000077", StringComparison.Ordinal)
                    .Replace("+832,33", "+800,00", StringComparison.Ordinal));
                File.WriteAllText(refused, "\"Wrong\",\"Columns\"\n\"1\",\"2\"\n");
                import.UseFiles([temp.PathTo("joint.csv"), gap, mixed, trade, refused]);
                // The new Rabobank accounts get an owner; the Trade Republic file waits, so Import shows its reason.
                foreach (var preview in import.Accounts.Where(preview => preview.IsNew && preview.TradeRepublicPath is null))
                {
                    preview.ChooseOwner(AccountOwner.Me);
                }

                // The same pick with every (i) open, next to the mockup that shows the open text.
                window.Height = 1600;
                SetAll(window, Screen.Import, true);
                Save(window, Path.Combine(folder!, "Import-ready-open-1920.png"));
                SetAll(window, Screen.Import, false);
                window.Height = height;
            }

            Save(window, Path.Combine(folder!, $"Import-ready-{width}.png"));
        }

        // The screens with every (i) open, next to the mockups that show the open text. Household
        // picks a stricter level first, so the warning line and its (i) show, as the mockup does.
        window.Width = 1920;
        window.Height = 1600;
        var household = (HouseholdViewModel)window.FindControl<HouseholdView>("HouseholdView")!.DataContext!;
        foreach (var screen in new[] { Screen.Household, Screen.Overview, Screen.Spending, Screen.FixedCosts, Screen.Values })
        {
            main.Selected = main.Screens.Single(item => item.Screen == screen);
            if (screen == Screen.Household)
            {
                household.LevelIndex = (int)AccountLevel.BalancesOnly;
            }

            SetAll(window, screen, true);
            Save(window, Path.Combine(folder!, $"{screen}-open-1920.png"));
            SetAll(window, screen, false);
            if (screen == Screen.Household)
            {
                household.LevelIndex = (int)AccountLevel.Everything;
            }
        }

        // The report, at the wide width: the waiting owner is chosen and the import runs.
        window.Width = 1920;
        window.Height = 1080;
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();
        foreach (var preview in import.Accounts.Where(preview => preview.IsNew))
        {
            preview.ChooseOwner(AccountOwner.Me);
        }

        import.Import();
        Save(window, Path.Combine(folder!, "Import-done-1920.png"));

        // Transactions on a damaged data page, so the picture shows the red read error.
        // DamageTable closes the given session.
        using (var damaged = MemoryDatabase.DamageTable(session, "Transactions"))
        {
            var broken = new MainWindow(damaged, vault, Language.English, _ => { });
            try
            {
                broken.Show();
                broken.Width = 1920;
                broken.Height = 1080;
                var brokenMain = (MainViewModel)broken.DataContext!;
                brokenMain.Selected = brokenMain.Screens.Single(item => item.Screen == Screen.Transactions);
                Dispatcher.UIThread.RunJobs();
                Save(broken, Path.Combine(folder!, "Transactions-error-1920.png"));
            }
            finally
            {
                broken.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }

        window.Close();
        RenderSetupWindows(temp, folder!);
        Dispatcher.UIThread.RunJobs();
    }

    private static void RenderSetupWindows(TempFolder temp, string folder)
    {
        var texts = Texts.For(Language.English);
        var vault = FileVault.At(temp.PathTo("setup"), new FakeKeyProtector());
        var first = new VaultWindow(vault, texts, VaultMode.FirstRun);
        first.Show();
        Save(first, Path.Combine(folder, "Window-first-run.png"));
        SetAll(first, true);
        Save(first, Path.Combine(folder, "Window-first-run-open.png"));
        SetAll(first, false);
        ((VaultViewModel)first.DataContext!).Create();
        Save(first, Path.Combine(folder, "Window-recovery-key.png"));
        first.Close();

        foreach (var (mode, name) in new[] { (VaultMode.Unlock, "unlock"), (VaultMode.Restore, "restore") })
        {
            var window = new VaultWindow(vault, texts, mode);
            window.Show();
            Save(window, Path.Combine(folder, $"Window-{name}.png"));
            window.Close();
        }

        // The app opens the failed window only with an error (App.ChooseStart), so draw it with one.
        var failed = new VaultWindow(vault, texts, VaultMode.Failed, initialError: texts.NotABackup);
        failed.Show();
        Save(failed, Path.Combine(folder, "Window-failed.png"));
        failed.Close();

        var message = new MessageWindow(texts, texts.RestoreWarning);
        message.Show();
        Save(message, Path.Combine(folder, "Window-message.png"));
        message.Close();
    }

    private static void SetAll(Window window, Screen screen, bool open) =>
        SetAll(window.FindControl<Control>($"{screen}View")!, open);

    private static void SetAll(Control root, bool open)
    {
        // A list row can materialize only in the first pass after a pick, so walk twice.
        for (var turn = 0; turn < 2; turn++)
        {
            Dispatcher.UIThread.RunJobs();
            foreach (var info in root.GetVisualDescendants().OfType<MoreInfo>())
            {
                info.IsOpen = open;
            }
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string path)
    {
        for (var turn = 0; turn < 3; turn++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(path, PngBitmapEncoderOptions.Default);
    }

    private static void Fill(VaultSession session, TempFolder temp, DateOnly today)
    {
        ImportAccount(session, temp, "joint.csv", FakeData.Account(11), AccountOwner.Both, 400000, Joint, 330000, today, 100, risingPayee: "Energie Voorbeeld");
        ImportAccount(session, temp, "me.csv", FakeData.Account(12), AccountOwner.Me, 900000, Own, -120000, today, 100);
        // The partner's data stops 25 days back, so the overview shows her date amber and a line to look at.
        ImportAccount(session, temp, "partner.csv", FakeData.Account(13), AccountOwner.Partner, 700000, Own, -110000, today.AddDays(-25), 30);
        NameAccount(session, FakeData.Account(11), "Joint current", AccountKind.Current);
        NameAccount(session, FakeData.Account(12), "Alex current", AccountKind.Current);
        NameAccount(session, FakeData.Account(13), "Sam savings", AccountKind.Savings);
        session.SetMetaValue(SettingKeys.MyName, "Alex");
        session.SetMetaValue(SettingKeys.PartnerName, "Sam");
        session.SetMetaValue(SettingKeys.LastBackup, today.AddDays(-19).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        session.SetHandValue(new HandValue(HandValueKind.House, AccountOwner.Both, today.AddMonths(-20), 41200000));
        session.SetHandValue(new HandValue(HandValueKind.Mortgage, AccountOwner.Both, today.AddMonths(-20), 27300500));
        session.SetHandValue(new HandValue(HandValueKind.Investments, AccountOwner.Me, today.AddMonths(-14), 986200));
        session.SetHandValue(new HandValue(HandValueKind.Pension, AccountOwner.Me, today.AddMonths(-3), 1430000));
        session.AddOwnIban(new OwnIban(FakeData.Account(21), "Savings elsewhere", AccountOwner.Me));
    }

    private static void NameAccount(VaultSession session, string iban, string name, AccountKind kind)
    {
        var account = session.FindAccount(iban, "EUR")!;
        account.Name = name;
        account.Kind = kind;
        session.UpdateAccount(account);
    }

    // One CSV per account, so the balances add up as in a real export; then categories by hand.
    // A rising payee costs a quarter more in the last four months, so the fixed costs show a price rise.
    private static void ImportAccount(VaultSession session, TempFolder temp, string file, string iban, AccountOwner owner, long start, (string Payee, long Cents, int Day, Category? Category)[] costs, long transfer, DateOnly today, int months, string? risingPayee = null)
    {
        // The column names of the made-up Rabobank export the import tests use.
        var header = File.ReadLines(TestFiles.PathOf("rabobank.csv")).First();
        var columns = header.Trim('"').Split("\",\"");
        var lines = new List<string> { header };
        var balance = start;
        var number = 0;
        void Row(DateOnly date, long cents, string payee, string other)
        {
            balance += cents;
            number++;
            var fields = new string[columns.Length];
            Array.Fill(fields, "");
            void Set(string column, string value) => fields[Array.IndexOf(columns, column)] = value;
            Set("IBAN/BBAN", iban);
            Set("Munt", "EUR");
            Set("Volgnr", $"{number}");
            Set("Datum", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Set("Bedrag", Amount(cents));
            Set("Saldo na trn", Amount(balance));
            Set("Tegenrekening IBAN/BBAN", other);
            Set("Naam tegenpartij", payee);
            Set("Omschrijving-1", "Voorbeeld " + payee);
            lines.Add(string.Join(',', fields.Select(field => $"\"{field}\"")));
        }

        long CentsOf((string Payee, long Cents, int Day, Category? Category) cost, int month) =>
            cost.Payee == risingPayee && month >= months - 4 ? cost.Cents * 5 / 4 : Vary(cost.Cents, month, cost.Day);

        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - months);
        for (var month = 0; month < months; month++)
        {
            var from = first.AddMonths(month);
            var payments = costs.Select(cost => (Date: from.AddDays(cost.Day - 1 + (IsFixed(cost.Cents, cost.Day) ? 0 : ((month * 5) + cost.Day) % 7)), Cents: CentsOf(cost, month), cost.Payee, Other: ""))
                .Append((Date: from.AddDays(24), Cents: transfer, Payee: "Eigen rekening Voorbeeld", Other: owner == AccountOwner.Both ? (month % 2 == 0 ? FakeData.Account(12) : FakeData.Account(13)) : FakeData.Account(11)));
            foreach (var payment in payments.Where(payment => payment.Date <= today).OrderBy(payment => payment.Date))
            {
                Row(payment.Date, payment.Cents, payment.Payee, payment.Other);
            }
        }

        var path = temp.PathTo(file);
        File.WriteAllLines(path, lines);
        new BankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice> { [new AccountKey(iban, "EUR")] = new(owner, AccountLevel.Everything) });
        var account = session.FindAccount(iban, "EUR")!;
        foreach (var transaction in session.ListTransactions(account.Id))
        {
            if (costs.FirstOrDefault(cost => cost.Payee == transaction.CounterpartyName).Category is { } category)
            {
                session.SetManualCategory(transaction.Id, category);
            }
        }
    }

    // Shop payments differ per month, fixed ones do not.
    private static long Vary(long cents, int month, int day) =>
        IsFixed(cents, day) ? cents : cents * (60 + (((month * 37) + (day * 13)) % 83)) / 100;

    private static bool IsFixed(long cents, int day) => cents is > 0 or < -100000 || day is 1 or 2 or 3 or 8 or 12 or 15;

    private static string Amount(long cents) =>
        (cents < 0 ? "-" : "+") + $"{Math.Abs(cents) / 100},{Math.Abs(cents) % 100:D2}";
}
