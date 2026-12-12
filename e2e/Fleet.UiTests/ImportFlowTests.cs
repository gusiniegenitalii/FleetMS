using System.Text.Json;
using FlaUI.Core.AutomationElements;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class ImportFlowTests
{
    private const string Password = "correct horse battery";

    private static double Serial(DateTime local) => (local - new DateTime(1899, 12, 30)).TotalDays;

    // A header row, one good row for T-17 and one row for a vehicle that does not exist.
    private static string WriteSheet(int delayMs)
    {
        var headers = SheetHeaders.Defaults;
        object?[][] rows =
        [
            [headers.Timestamp, headers.Vehicle, headers.Category, headers.Description, headers.Urgency, headers.Attachment],
            [Serial(new DateTime(2026, 3, 5, 12, 0, 0)), "T-17", "Brakes", "Noise when braking", SheetHeaders.UrgencyValues[2], null],
            [Serial(new DateTime(2026, 3, 5, 13, 0, 0)), "X-99", "Brakes", "Unknown vehicle", SheetHeaders.UrgencyValues[0], null],
        ];
        var path = Path.Combine(Path.GetTempPath(), "fleet-sheet-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { delayMs, rows }));
        return path;
    }

    private static async Task<AppHost> StartSignedIn(TestDatabase db, Role role, int delayMs)
    {
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new NewUser("user1", "User", role), Passwords.Hash(Password), DateTimeOffset.UtcNow);
            await store.CreateCategory("Brakes");
            await store.CreateVehicle(new VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow);
        }

        var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password), WriteSheet(delayMs));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "user1");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        host.WaitWindow("MainWindow");
        return host;
    }

    private static void OpenImport(Window main)
    {
        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Import)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "RunImportButton").IsOffscreen == false));
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Mechanic)]
    public async Task S3_15_The_import_window_runs_the_import_and_shows_the_summary_and_the_error_rows(Role role)
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedIn(db, role, delayMs: 0);
        var main = host.WaitWindow("MainWindow");
        OpenImport(main);
        Assert.True(Ui.Find(main, "RunImportButton").IsEnabled);

        Ui.Click(main, "RunImportButton");

        var summary = Translator.T(Locale.Ru, MessageKey.Import_Summary, ("read", 2), ("imported", 1), ("skipped", 0), ("failed", 1));
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "ImportSummary").Name == summary));
        var issue = Translator.T(
            Locale.Ru,
            MessageKey.Import_Issue,
            ("row", 3),
            ("message", Translator.T(Locale.Ru, MessageKey.Error_VehicleUnknown)));
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "ImportIssues").FindFirstDescendant(cf => cf.ByName(issue)) is not null));
        Assert.True(Ui.Find(main, "RunImportButton").IsEnabled);
    }

    [Fact]
    public async Task S3_15_The_run_button_is_disabled_while_the_import_runs_and_the_window_passes_the_accessibility_check()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedIn(db, Role.Mechanic, delayMs: 3000);
        var main = host.WaitWindow("MainWindow");
        OpenImport(main);

        Ui.Click(main, "RunImportButton");

        Assert.True(Ui.WaitFor(() => !Ui.Find(main, "RunImportButton").IsEnabled, TimeSpan.FromSeconds(2)));
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "RunImportButton").IsEnabled, TimeSpan.FromSeconds(15)));
        foreach (var id in new[] { "RunImportButton", "ImportSummary", "ImportIssues", "ImportRuns" })
        {
            Assert.False(string.IsNullOrWhiteSpace(Ui.Find(main, id).Name), $"{id} has no accessible name.");
        }
    }
}
