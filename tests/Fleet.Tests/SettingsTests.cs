using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;
using Npgsql;

namespace Fleet.Tests;

public class SettingsTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static string Text(ErrorCode code) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));

    private static AppSettings Saved(string password) => Builders.ValidSettings() with
    {
        Database = Builders.ValidSettings().Database with { PasswordProtected = new FakeProtector().Protect(password) },
    };

    private sealed class Rig
    {
        public Rig(Func<string, Task<IFleetStore>>? open = null)
        {
            Session = new Session();
            State = new AppState();
            Store = new FakeSettingsStore();
            Audit = new FakeAudit();
            Open = open ?? (_ => throw new InvalidOperationException("The database must not be opened here."));
        }

        public Session Session { get; }

        public AppState State { get; }

        public FakeSettingsStore Store { get; }

        public FakeAudit Audit { get; }

        public Func<string, Task<IFleetStore>> Open { get; }

        public SettingsViewModel Create() => new(Session, State, Store, new FakeProtector(), Audit, Open);
    }

    private static NpgsqlConnectionStringBuilder Admin() => new(Environment.GetEnvironmentVariable("FLEET_TEST_DB"));

    private static void FillValid(SettingsViewModel model)
    {
        var admin = Admin();
        model.Host = admin.Host!;
        model.Port = admin.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        model.DatabaseName = admin.Database!;
        model.User = admin.Username!;
        model.SpreadsheetId = " sheet-id ";
        model.KeyPath = "key.json";
        model.SheetTimeZone = "Asia/Novokuznetsk";
        model.FormUrlTemplate = "https://forms.example/x?fleet={fleetNumber}";
    }

    private static Func<string, Task<IFleetStore>> InSchema(StoreFixture db) =>
        async connection => await FleetStore.Open(
            new NpgsqlConnectionStringBuilder(connection) { SearchPath = db.Schema }.ConnectionString,
            db.Schema);

    [Fact]
    public async Task S1_10_Every_invalid_field_is_reported_at_once_and_nothing_is_written()
    {
        var rig = new Rig();
        var model = rig.Create();

        var result = await model.Save(string.Empty);

        Assert.Equal(ErrorCode.SettingsInvalid, result.Error);
        Assert.Equal(
            new[]
            {
                "database.host", "database.name", "database.user", "database.passwordProtected", "sheet.spreadsheetId",
                "sheet.serviceAccountKeyPath", "sheet.timeZone", "form.urlTemplate", "display.timeZone",
            }.Order(),
            model.Errors.Keys.Order());
        Assert.All(model.Errors.Values, text => Assert.Equal(Text(ErrorCode.SettingsInvalid), text));
        Assert.True(model.StatusIsError);
        Assert.Empty(rig.Store.Saved);
        Assert.Empty(rig.Audit.Events);
        Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task S1_10_Numbers_that_are_not_numbers_or_are_out_of_range_are_reported()
    {
        var rig = new Rig();
        var model = rig.Create();
        FillValid(model);
        model.Port = "abc";
        model.AutoMinutes = "-5";
        model.StaleHours = "0";

        await model.Save("password");

        Assert.Contains("database.port", model.Errors.Keys);
        Assert.Contains("import.autoMinutes", model.Errors.Keys);
        Assert.Contains("alerts.staleHours", model.Errors.Keys);
        Assert.Equal(3, model.Errors.Count);
        Assert.Empty(rig.Store.Saved);
    }

    [Fact]
    public async Task S1_10_A_valid_form_is_saved_through_the_store_with_the_plain_password_for_it_to_protect()
    {
        var rig = new Rig();
        var model = rig.Create();
        FillValid(model);

        var result = await model.Save("secret-pass");

        Assert.True(result.Ok);
        var (settings, password) = Assert.Single(rig.Store.Saved);
        Assert.Equal("secret-pass", password);
        Assert.Equal("sheet-id", settings.Sheet.SpreadsheetId);
        Assert.Equal(SheetHeaders.DefaultTabName, settings.Sheet.TabName);
        Assert.Equal(SheetHeaders.Defaults, settings.Sheet.Headers);
        Assert.Equal("Asia/Novokuznetsk", settings.DisplayTimeZone);
        Assert.Equal(5, settings.ImportAutoMinutes);
        Assert.Equal(4, settings.StaleHours);
        Assert.Empty(model.Errors);
        Assert.False(model.StatusIsError);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Settings_Saved), model.StatusText);
        Assert.Equal(("settings.saved", (long?)null), Assert.Single(rig.Audit.Events));
        Assert.NotNull(rig.State.Settings);
        Assert.NotEqual("secret-pass", rig.State.Settings!.Database.PasswordProtected);
    }

    [Fact]
    public async Task S1_10_A_different_display_zone_and_headers_are_kept()
    {
        var rig = new Rig();
        var model = rig.Create();
        FillValid(model);
        model.DisplayTimeZone = " UTC ";
        model.HeaderUrgency = "Urgency column";
        model.AutoMinutes = "0";

        await model.Save("secret-pass");

        var settings = rig.Store.Saved[0].Settings;
        Assert.Equal("UTC", settings.DisplayTimeZone);
        Assert.Equal("Urgency column", settings.Sheet.Headers.Urgency);
        Assert.Equal(0, settings.ImportAutoMinutes);
    }

    [Fact]
    public async Task S1_10_An_empty_password_box_keeps_the_saved_password()
    {
        var rig = new Rig();
        rig.State.Settings = Saved("saved-pass");
        rig.Session.SignIn(new User(1, "boss", "Boss", Role.Admin, true, Start));
        var model = rig.Create();

        Assert.Equal(rig.State.Settings.Database.Host, model.Host);
        Assert.Equal("5432", model.Port);

        var result = await model.Save(string.Empty);

        Assert.True(result.Ok);
        Assert.Equal("saved-pass", rig.Store.Saved[0].Password);
        Assert.Equal(("settings.saved", (long?)1), Assert.Single(rig.Audit.Events));
    }

    [Fact]
    public async Task S1_10_A_saved_password_that_cannot_be_read_must_be_typed_again()
    {
        var rig = new Rig();
        rig.State.Settings = Builders.ValidSettings();
        rig.Session.SignIn(new User(1, "boss", "Boss", Role.Admin, true, Start));
        var model = rig.Create();

        await model.Save(string.Empty);

        Assert.Equal(new[] { "database.passwordProtected" }, model.Errors.Keys);
        rig.State.Settings = Builders.ValidSettings() with { Database = Builders.ValidSettings().Database with { PasswordProtected = "not base64 at all!" } };
        await rig.Create().Save(string.Empty);
        Assert.Empty(rig.Store.Saved);
    }

    [Fact]
    public async Task S1_10_Only_an_administrator_changes_existing_settings()
    {
        var rig = new Rig();
        rig.State.Settings = Saved("saved-pass");
        rig.State.Store = System.Reflection.DispatchProxy.Create<IFleetStore, LoginTests.OverrideProxy>();
        var model = rig.Create();

        Assert.False(model.CanEdit);
        Assert.Equal(CommandResult.Ignored, await model.Save("x"));

        rig.Session.SignIn(new User(2, "mech", "Mech", Role.Mechanic, true, Start));
        Assert.False(model.CanEdit);
        Assert.Equal(CommandResult.Ignored, await model.TestDatabase("x"));
        Assert.Empty(rig.Store.Saved);

        rig.Session.SignIn(new User(1, "boss", "Boss", Role.Admin, true, Start));
        Assert.True(model.CanEdit);
    }

    [Fact]
    public void S1_10_Anyone_may_fill_the_settings_while_the_database_is_not_connected()
    {
        var rig = new Rig();
        Assert.True(rig.Create().CanEdit);

        rig.State.Settings = Saved("saved-pass");
        Assert.True(rig.Create().CanEdit);
    }

    [Fact]
    public void S1_10_A_problem_found_after_saving_is_shown_in_the_status()
    {
        var model = new Rig().Create();

        model.ShowError(ErrorCode.DatabaseUnavailable);

        Assert.Equal(Text(ErrorCode.DatabaseUnavailable), model.StatusText);
        Assert.True(model.StatusIsError);
    }

    [Fact]
    public async Task S1_10_A_second_command_while_one_is_running_is_ignored()
    {
        await using var db = await StoreFixture.Create();
        var rig = new Rig(InSchema(db));
        var model = rig.Create();
        FillValid(model);

        var test = model.TestDatabase("unused");
        var save = model.Save("unused");

        Assert.Equal(CommandResult.Ignored, await save);
        Assert.True((await test).Ok);
        Assert.Empty(rig.Store.Saved);
        Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task S1_10_The_database_test_succeeds_against_a_reachable_server()
    {
        await using var db = await StoreFixture.Create();
        var model = new Rig(InSchema(db)).Create();
        FillValid(model);

        var result = await model.TestDatabase("unused");

        Assert.True(result.Ok);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Settings_TestOk), model.StatusText);
        Assert.False(model.StatusIsError);
    }

    [Fact]
    public async Task S1_10_The_database_test_tells_three_failures_apart()
    {
        await using var db = await StoreFixture.Create();
        var rig = new Rig(InSchema(db));

        var unreachable = rig.Create();
        FillValid(unreachable);
        unreachable.Port = "1";
        var unreachableResult = await unreachable.TestDatabase("unused");

        var denied = rig.Create();
        FillValid(denied);
        denied.User = "no_such_role_" + Guid.NewGuid().ToString("N");
        var deniedResult = await denied.TestDatabase("unused");

        await using (var store = await db.OpenStore())
        {
            Assert.Equal(1, await store.SchemaVersion());
        }

        await db.ExecuteAsync("INSERT INTO \"__EFMigrationsHistory\" SELECT '99991231235959_FromTheFuture', '10.0.15'");
        var newer = rig.Create();
        FillValid(newer);
        var newerResult = await newer.TestDatabase("unused");

        Assert.Equal(ErrorCode.DatabaseUnavailable, unreachableResult.Error);
        Assert.Equal(ErrorCode.DatabaseAccessDenied, deniedResult.Error);
        Assert.Equal(ErrorCode.SchemaNewer, newerResult.Error);
        var texts = new[] { unreachable.StatusText, denied.StatusText, newer.StatusText };
        Assert.Equal(3, texts.Distinct().Count());
        Assert.Equal(Text(ErrorCode.DatabaseUnavailable), unreachable.StatusText);
        Assert.All(new[] { unreachable, denied, newer }, m => Assert.True(m.StatusIsError));
    }

    [Fact]
    public async Task S1_10_The_database_test_does_not_open_the_database_when_its_fields_are_invalid()
    {
        var rig = new Rig();
        var model = rig.Create();
        FillValid(model);
        model.Host = " ";

        var result = await model.TestDatabase("unused");

        Assert.Equal(ErrorCode.SettingsInvalid, result.Error);
        Assert.Contains("database.host", model.Errors.Keys);
    }

    [Fact]
    public void S1_11_The_settings_window_shows_why_it_was_opened()
    {
        var rig = new Rig();
        rig.State.StartupError = ErrorCode.DatabaseAccessDenied;

        var model = rig.Create();

        Assert.Equal(Text(ErrorCode.DatabaseAccessDenied), model.StatusText);
        Assert.True(model.StatusIsError);
        Assert.Equal(string.Empty, new Rig().Create().StatusText);
    }

    private static StartupFlow Flow(Rig rig, FakeNavigator navigator, Func<string, Task<IFleetStore>>? open = null) =>
        new(rig.Store, new FakeProtector(), open ?? rig.Open, navigator, rig.State);

    [Theory]
    [InlineData(SettingsLoadStatus.Missing)]
    [InlineData(SettingsLoadStatus.Corrupt)]
    public async Task S1_11_Missing_or_corrupt_settings_open_the_settings_window_without_a_crash(SettingsLoadStatus status)
    {
        var rig = new Rig();
        rig.Store.Next = new SettingsLoad(status, null);
        var navigator = new FakeNavigator();

        var result = await Flow(rig, navigator).Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, null), result);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.Shown);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.KeptOpen);
        Assert.Null(rig.State.Store);
        Assert.Null(rig.State.StartupError);
    }

    [Fact]
    public async Task S1_11_Settings_that_fail_the_rules_open_the_settings_window()
    {
        var rig = new Rig();
        rig.Store.Next = new SettingsLoad(SettingsLoadStatus.Ok, Saved("pw") with { FormUrlTemplate = string.Empty });
        var navigator = new FakeNavigator();

        var result = await Flow(rig, navigator).Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, ErrorCode.SettingsInvalid), result);
        Assert.Equal(ErrorCode.SettingsInvalid, rig.State.StartupError);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.Shown);
    }

    [Theory]
    [InlineData("not base64 at all!")]
    [InlineData("QUJD")]
    public async Task S1_11_A_password_that_cannot_be_unprotected_opens_the_settings_window(string blob)
    {
        var rig = new Rig();
        var settings = Builders.ValidSettings();
        rig.Store.Next = new SettingsLoad(SettingsLoadStatus.Ok, settings with { Database = settings.Database with { PasswordProtected = blob } });
        var navigator = new FakeNavigator();

        var result = await Flow(rig, navigator).Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, ErrorCode.SettingsInvalid), result);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.Shown);
    }

    [Fact]
    public async Task S1_11_An_unreachable_database_opens_the_settings_window_with_the_reason()
    {
        var rig = new Rig();
        rig.Store.Next = new SettingsLoad(SettingsLoadStatus.Ok, Saved("pw"));
        var navigator = new FakeNavigator();

        var result = await Flow(rig, navigator, _ => throw new FleetStoreException(ErrorCode.DatabaseUnavailable, "down")).Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, ErrorCode.DatabaseUnavailable), result);
        Assert.Equal(ErrorCode.DatabaseUnavailable, rig.State.StartupError);
        Assert.NotNull(rig.State.Settings);
        Assert.Null(rig.State.Store);
    }

    [Fact]
    public async Task S1_6_An_empty_users_table_opens_the_first_run_window_and_a_filled_one_the_login_window()
    {
        await using var db = await StoreFixture.Create();
        var rig = new Rig();
        rig.Store.Next = new SettingsLoad(SettingsLoadStatus.Ok, Saved("pw"));
        var navigator = new FakeNavigator();
        string? seen = null;
        Func<string, Task<IFleetStore>> open = async connection =>
        {
            seen = connection;
            return await db.OpenStore();
        };

        var first = await Flow(rig, navigator, open).Run();

        Assert.Equal(new StartupResult(StartupStep.FirstRun, null), first);
        Assert.NotNull(rig.State.Store);
        Assert.Contains("Password=pw", seen, StringComparison.Ordinal);
        Assert.Contains("Host=db.local", seen, StringComparison.Ordinal);

        await rig.State.Store!.CreateUser(new NewUser("boss", "Boss", Role.Admin), "hash", Start);
        var second = await Flow(rig, navigator, open).Run();

        Assert.Equal(new StartupResult(StartupStep.Login, null), second);
        Assert.Equal(new[] { WindowKind.FirstRun, WindowKind.Login }, navigator.Shown);
    }

    [Fact]
    public async Task SE_1_Invalid_settings_open_the_settings_window_that_lists_every_wrong_value_and_the_database_stays_closed()
    {
        var rig = new Rig();
        rig.Store.Next = new SettingsLoad(SettingsLoadStatus.Ok, Saved("pw") with { FormUrlTemplate = string.Empty, StaleHours = 0, ImportAutoMinutes = 5000 });
        var navigator = new FakeNavigator();

        var result = await Flow(rig, navigator).Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, ErrorCode.SettingsInvalid), result);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.Shown);
        Assert.Null(rig.State.Store);
        var model = rig.Create();
        Assert.Equal(new[] { "alerts.staleHours", "form.urlTemplate", "import.autoMinutes" }, model.Errors.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal(Text(ErrorCode.SettingsInvalid), model.StatusText);
        Assert.Equal("0", model.StaleHours);
    }
}
