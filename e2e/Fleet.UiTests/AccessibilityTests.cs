using FlaUI.Core.AutomationElements;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class AccessibilityTests
{
    private const string Password = "correct horse battery";

    private static void AssertControls(Window window, params string[] automationIds)
    {
        foreach (var id in automationIds)
        {
            var element = Ui.Find(window, id);
            Assert.False(string.IsNullOrWhiteSpace(element.Name), $"{id} has no accessible name.");
        }
    }

    private static async Task<AppHost> StartSignedInAdmin(TestDatabase db)
    {
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("boss", "Boss", Fleet.Core.Role.Admin), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        }

        var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "boss");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        host.WaitWindow("MainWindow");
        return host;
    }

    [Fact]
    public void S1_13_The_settings_window_names_all_its_controls()
    {
        using var host = AppHost.Start();

        var window = host.WaitWindow("SettingsWindow");

        AssertControls(
            window,
            "HostField", "PortField", "DatabaseNameField", "UserField", "DatabasePasswordField", "SpreadsheetIdField",
            "TabNameField", "KeyPathField", "SheetTimeZoneField", "HeaderTimestampField", "HeaderVehicleField",
            "HeaderCategoryField", "HeaderDescriptionField", "HeaderUrgencyField", "HeaderAttachmentField",
            "FormUrlTemplateField", "AutoMinutesField", "StaleHoursField", "DisplayTimeZoneField", "TestDatabaseButton",
            "SaveButton", "CloseButton");
    }

    [Fact]
    public void S1_13_The_settings_window_links_every_error_to_its_field()
    {
        using var host = AppHost.Start();
        var window = host.WaitWindow("SettingsWindow");

        Ui.Click(window, "SaveButton");

        var expected = Translator.T(Locale.Ru, MessageKey.Error_SettingsInvalid);
        Assert.True(Ui.WaitFor(() => Ui.HelpText(Ui.Find(window, "HostField")) == expected));
        Assert.Equal(expected, Ui.HelpText(Ui.Find(window, "SpreadsheetIdField")));
        Assert.Equal(expected, Ui.HelpText(Ui.Find(window, "FormUrlTemplateField")));
        Assert.Equal(expected, Ui.HelpText(Ui.Find(window, "DatabasePasswordField")));
    }

    [Fact]
    public void S1_13_The_first_run_window_names_its_controls_and_links_errors_to_fields()
    {
        using var db = TestDatabase.Create();
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var window = host.WaitWindow("FirstRunWindow");
        AssertControls(window, "LoginField", "DisplayNameField", "PasswordField", "CreateButton");

        Ui.Click(window, "CreateButton");

        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.HelpText(Ui.Find(window, "LoginField")))));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_LoginRequired), Ui.HelpText(Ui.Find(window, "LoginField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_DisplayNameRequired), Ui.HelpText(Ui.Find(window, "DisplayNameField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_PasswordRequired), Ui.HelpText(Ui.Find(window, "PasswordField")));
    }

    [Fact]
    public async Task S1_13_The_login_window_names_its_controls_and_announces_errors()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("boss", "Boss", Fleet.Core.Role.Admin), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var window = host.WaitWindow("LoginWindow");
        AssertControls(window, "LoginField", "PasswordField", "SignInButton", "OpenSettingsButton");

        Ui.Type(window, "LoginField", "boss");
        Ui.Type(window, "PasswordField", "wrong password here");
        Ui.Click(window, "SignInButton");

        var expected = Translator.T(Locale.Ru, MessageKey.Error_LoginFailed);
        Assert.True(Ui.WaitFor(() => Ui.Find(window, "LoginError").Name.Contains(expected, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task S1_13_The_users_view_and_the_edit_dialog_name_their_controls()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Users)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "UsersGrid").IsOffscreen == false));
        AssertControls(main, "CreateUserButton", "EditUserButton", "ActivateUserButton", "DeactivateUserButton", "UsersGrid", "SignOutButton");

        Ui.Click(main, "CreateUserButton");
        var dialog = host.WaitWindow("UserEditDialog");
        AssertControls(dialog, "LoginField", "DisplayNameField", "RoleField", "PasswordField", "SaveButton", "CancelButton");

        Ui.Click(dialog, "SaveButton");

        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.HelpText(Ui.Find(dialog, "LoginField")))));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_LoginRequired), Ui.HelpText(Ui.Find(dialog, "LoginField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_DisplayNameRequired), Ui.HelpText(Ui.Find(dialog, "DisplayNameField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_RoleInvalid), Ui.HelpText(Ui.Find(dialog, "RoleField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_PasswordRequired), Ui.HelpText(Ui.Find(dialog, "PasswordField")));
    }

    [Fact]
    public async Task S2_12_The_vehicles_view_and_its_dialogs_name_their_controls()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Vehicles)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "VehiclesGrid").IsOffscreen == false));
        AssertControls(main, "VehicleSearchField", "ShowInactiveCheck", "CreateVehicleButton", "EditVehicleButton", "VehicleQrButton", "ActivateVehicleButton", "DeactivateVehicleButton", "VehiclesGrid");

        Ui.Click(main, "CreateVehicleButton");
        var dialog = host.WaitWindow("VehicleEditDialog");
        AssertControls(dialog, "FleetNumberField", "PlateField", "MakeField", "ModelField", "MileageField", "LastServiceField", "SaveButton", "CancelButton");

        Ui.Click(dialog, "SaveButton");

        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.HelpText(Ui.Find(dialog, "FleetNumberField")))));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_FleetNumberRequired), Ui.HelpText(Ui.Find(dialog, "FleetNumberField")));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_PlateRequired), Ui.HelpText(Ui.Find(dialog, "PlateField")));
    }

    [Fact]
    public async Task S2_12_The_categories_view_names_its_controls()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Categories)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "CategoriesGrid").IsOffscreen == false));

        AssertControls(main, "CategoryNameField", "CreateCategoryButton", "RenameCategoryButton", "ActivateCategoryButton", "DeactivateCategoryButton", "CategoriesGrid");
    }

    [Theory]
    [InlineData(Fleet.Core.Role.Mechanic)]
    [InlineData(Fleet.Core.Role.Admin)]
    public async Task S4_12_The_requests_view_and_the_card_name_their_controls(Fleet.Core.Role role)
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("user1", "User", role), Passwords.Hash(Password), DateTimeOffset.UtcNow);
            var car = (await store.CreateVehicle(new Fleet.Core.VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow)).Value!;
            var category = (await store.CreateCategory("Brakes")).Value!;
            await store.InsertImported(new[] { new Fleet.Core.ImportedRequest("a11y-1", 2, car.Id, category.Id, "Noise", Fleet.Core.Urgency.High, null, DateTimeOffset.UtcNow) }, DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "user1");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Requests)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "RequestsGrid").FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.DataItem)) is not null));
        AssertControls(main, "RequestStatusFilter", "RequestUrgencyFilter", "RequestCategoryFilter", "RequestSearchField", "RequestsGrid");

        Ui.Find(main, "RequestsGrid").FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.DataItem))!.Patterns.SelectionItem.Pattern.Select();
        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.Find(main, "RequestTitle").Name)));
        AssertControls(main, "RequestTitle", "RequestStatusBadge", "RequestDescription", "RequestHistory");
        var form = Ui.WaitFor(() => main.FindFirstDescendant(cf => cf.ByAutomationId("ApplyStatusButton")) is { IsOffscreen: false });
        Assert.Equal(role == Fleet.Core.Role.Mechanic, form);
        if (role == Fleet.Core.Role.Mechanic)
        {
            AssertControls(main, "TargetStatusField", "DiagnosisField", "WorkDoneField", "PartsNoteField", "RejectReasonField", "ApplyStatusButton");
        }
    }

    [Fact]
    public async Task S5_10_The_vehicle_card_and_the_history_name_their_controls_and_show_the_state_in_words()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("user5", "User", Fleet.Core.Role.Mechanic), Passwords.Hash(Password), DateTimeOffset.UtcNow);
            var car = (await store.CreateVehicle(new Fleet.Core.VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow)).Value!;
            var category = (await store.CreateCategory("Brakes")).Value!;
            await store.InsertImported(new[] { new Fleet.Core.ImportedRequest("a11y-5", 2, car.Id, category.Id, "Noise", Fleet.Core.Urgency.High, null, DateTimeOffset.UtcNow.AddDays(-1)) }, DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "user5");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_History)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "HistoryGrid").IsOffscreen == false));
        AssertControls(main, "HistoryVehicleFilter", "HistoryCategoryFilter", "HistoryPeriodFilter", "HistoryScopeFilter", "HistoryGrid", "HistoryRepeats");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Vehicles)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "VehiclesGrid").FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.DataItem)) is not null));
        Ui.Find(main, "VehiclesGrid").FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.DataItem))!.Patterns.SelectionItem.Pattern.Select();
        Ui.Click(main, "OpenVehicleButton");

        var card = host.WaitWindow("VehicleDetailsView");
        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.Find(card, "CardState").Name)));
        AssertControls(card, "CardInfo", "CardState", "CardFaults", "CardFinished", "CardRepeats", "CardEditButton", "CardQrButton");
        Assert.Contains(Translator.T(Locale.Ru, MessageKey.State_Attention), Ui.Find(card, "CardState").Name, StringComparison.Ordinal);
        Ui.Click(card, "CardCloseButton");
    }

    [Fact]
    public async Task SE_6_The_about_window_shows_the_version_of_the_application_and_of_the_schema()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");

        Ui.Click(main, "AboutButton");

        var about = host.WaitWindow("AboutWindow");
        Assert.Contains(AppInfo.Version, Ui.Find(about, "AboutVersion").Name, StringComparison.Ordinal);
        Assert.True(Ui.WaitFor(() => Ui.Find(about, "AboutSchema").Name.EndsWith("1", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task S6_10_The_notifications_view_marks_unread_in_words_and_the_menu_shows_the_count()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("user6", "User", Fleet.Core.Role.Mechanic), Passwords.Hash(Password), DateTimeOffset.UtcNow);
            var car = (await store.CreateVehicle(new Fleet.Core.VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow)).Value!;
            var category = (await store.CreateCategory("Brakes")).Value!;
            await store.InsertImported(new[] { new Fleet.Core.ImportedRequest("a11y-6", 2, car.Id, category.Id, "Noise", Fleet.Core.Urgency.High, null, DateTimeOffset.UtcNow) }, DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "user6");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        var main = host.WaitWindow("MainWindow");

        var unreadTitle = Translator.T(Locale.Ru, MessageKey.Menu_NotificationsUnread, ("count", 1));
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(unreadTitle)) is not null));
        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(unreadTitle))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "NotificationsGrid").IsOffscreen == false));
        AssertControls(main, "NotificationsGrid", "MarkReadButton", "MarkAllReadButton");
        var unreadWord = Translator.T(Locale.Ru, MessageKey.Notifications_New);
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "NotificationsGrid").FindFirstDescendant(cf => cf.ByName(unreadWord)) is not null));

        Ui.Click(main, "MarkAllReadButton");

        Assert.True(Ui.WaitFor(() => Ui.Find(main, "NotificationsGrid").FindFirstDescendant(cf => cf.ByName(unreadWord)) is null));
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Notifications))) is not null));
    }

    [Fact]
    public async Task S7_8_The_analytics_window_names_its_controls_and_every_table_has_column_titles()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("user7", "User", Fleet.Core.Role.Mechanic), Passwords.Hash(Password), DateTimeOffset.UtcNow);
            var car = (await store.CreateVehicle(new Fleet.Core.VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow)).Value!;
            var category = (await store.CreateCategory("Brakes")).Value!;
            await store.InsertImported(new[] { new Fleet.Core.ImportedRequest("a11y-7", 2, car.Id, category.Id, "Noise", Fleet.Core.Urgency.High, null, DateTimeOffset.UtcNow.AddDays(-2)) }, DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "user7");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        var main = host.WaitWindow("MainWindow");

        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Analytics)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "AnalyticsPeriodFilter").IsOffscreen == false));
        AssertControls(main, "AnalyticsPeriodFilter", "AnalyticsExportButton");
        foreach (var key in new[]
        {
            MessageKey.Analytics_BlockFleet, MessageKey.Analytics_BlockRequests, MessageKey.Analytics_BlockCategories, MessageKey.Analytics_BlockTopVehicles,
            MessageKey.Analytics_BlockRepeating, MessageKey.Analytics_BlockAverages, MessageKey.Analytics_BlockWeekly,
        })
        {
            var title = Translator.T(Locale.Ru, key);
            Assert.True(Ui.WaitFor(() => main.FindFirstDescendant(cf => cf.ByName(title)) is not null), "No table named " + title);
        }

        Assert.True(Ui.WaitFor(() => main.FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Analytics_ColumnLabel))) is not null));
        Assert.True(Ui.WaitFor(() => main.FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Analytics_ColumnValue))) is not null));
    }
}
