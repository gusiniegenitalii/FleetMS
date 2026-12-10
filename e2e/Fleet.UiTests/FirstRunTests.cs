using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class FirstRunTests
{
    private const string Password = "correct horse battery";

    [Fact]
    public void S1_6_The_first_run_creates_an_administrator_who_signs_in_and_out()
    {
        using var db = TestDatabase.Create();
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));

        var first = host.WaitWindow("FirstRunWindow");
        Ui.Type(first, "LoginField", "boss");
        Ui.Type(first, "DisplayNameField", "Boss");
        Ui.Type(first, "PasswordField", Password);
        Ui.Click(first, "CreateButton");

        var login = host.WaitWindow("LoginWindow");
        Assert.False(host.HasWindow("FirstRunWindow"));
        Ui.Type(login, "LoginField", "boss");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");

        var main = host.WaitWindow("MainWindow");
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Title_Main), main.Title);
        Assert.Equal("Boss", Ui.Find(main, "UserName").Name);
        Assert.False(host.HasWindow("LoginWindow"));

        Ui.Click(main, "SignOutButton");
        host.WaitWindow("LoginWindow");
        Assert.True(Ui.WaitFor(() => !host.HasWindow("MainWindow")));
    }

    [Fact]
    public async Task S1_6_The_first_run_window_does_not_open_when_users_exist()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("boss", "Boss", Fleet.Core.Role.Admin), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        }

        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));

        host.WaitWindow("LoginWindow");
        Assert.False(host.HasWindow("FirstRunWindow"));
    }

    [Fact]
    public void S1_11_A_corrupt_settings_file_opens_the_settings_window_and_is_kept_as_bad()
    {
        using var host = AppHost.Start("{ this is not json");

        host.WaitWindow("SettingsWindow");

        Assert.True(File.Exists(host.SettingsPath + ".bad"));
        Assert.False(File.Exists(host.SettingsPath));
    }
}
