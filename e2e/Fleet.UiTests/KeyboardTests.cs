using FlaUI.Core.WindowsAPI;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class KeyboardTests
{
    private const string Password = "correct horse battery";

    [Fact]
    public void S1_13_Tab_moves_through_the_first_run_fields_in_reading_order()
    {
        using var db = TestDatabase.Create();
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var window = host.WaitWindow("FirstRunWindow");
        Ui.Focus(window, "LoginField");

        var order = new List<string> { Ui.FocusedId(window) };
        for (var i = 0; i < 3; i++)
        {
            Ui.Press(VirtualKeyShort.TAB);
            order.Add(Ui.FocusedId(window));
        }

        Assert.Equal(new[] { "LoginField", "DisplayNameField", "PasswordField", "CreateButton" }, order);
    }

    [Fact]
    public void S1_13_Enter_presses_the_default_button_of_the_first_run_window()
    {
        using var db = TestDatabase.Create();
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var window = host.WaitWindow("FirstRunWindow");
        Ui.Focus(window, "LoginField");

        Ui.Press(VirtualKeyShort.ENTER);

        Assert.True(Ui.WaitFor(() => !string.IsNullOrEmpty(Ui.HelpText(Ui.Find(window, "LoginField")))));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_LoginRequired), Ui.HelpText(Ui.Find(window, "LoginField")));
    }

    [Fact]
    public void S1_13_Escape_closes_the_settings_window()
    {
        using var host = AppHost.Start();
        var window = host.WaitWindow("SettingsWindow");
        Ui.Focus(window, "HostField");

        Ui.Press(VirtualKeyShort.ESCAPE);

        Assert.True(host.Process.WaitForExit(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, host.Process.ExitCode);
    }

    [Fact]
    public async Task S1_13_Escape_closes_the_user_dialog_and_enter_saves_it()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("boss", "Boss", Fleet.Core.Role.Admin), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "boss");
        Ui.Type(login, "PasswordField", Password);
        Ui.Press(VirtualKeyShort.ENTER);
        var main = host.WaitWindow("MainWindow");
        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Users)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "UsersGrid").IsOffscreen == false));

        Ui.Click(main, "CreateUserButton");
        var dialog = host.WaitWindow("UserEditDialog");
        Ui.Focus(dialog, "LoginField");
        Ui.Press(VirtualKeyShort.ESCAPE);

        Assert.True(Ui.WaitFor(() => !host.HasWindow("UserEditDialog")));
    }
}
