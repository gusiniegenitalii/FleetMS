using Fleet.Core;
using Fleet.Presentation;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class ShellTests
{
    private static readonly User Mechanic = new(1, "mech", "Mech", Role.Mechanic, true, DateTimeOffset.UnixEpoch);

    [Fact]
    public void S1_1_The_shell_shows_the_user_name_and_the_menu_of_the_role()
    {
        var session = new Session();
        session.SignIn(Mechanic);
        var shell = new ShellViewModel(session, new FakeNavigator(), new FakeAudit());

        Assert.Equal("Mech", shell.UserName);
        Assert.NotEmpty(shell.Menu);
        Assert.DoesNotContain(shell.Menu, m => m.Section == MenuSection.Users);
    }

    [Fact]
    public void S1_5_Signing_out_clears_the_session_and_returns_to_the_login_window()
    {
        var session = new Session();
        session.SignIn(Mechanic);
        var navigator = new FakeNavigator();
        var audit = new FakeAudit();
        var shell = new ShellViewModel(session, navigator, audit);
        shell.Navigate(MenuSection.Requests);

        shell.SignOut();

        Assert.False(session.IsSignedIn);
        Assert.Null(shell.CurrentSection);
        Assert.Equal(new[] { WindowKind.Login }, navigator.Shown);
        Assert.Equal(new[] { WindowKind.Login }, navigator.KeptOpen);
        Assert.Equal(("logout", (long?)1), Assert.Single(audit.Events));
        Assert.Empty(shell.Menu);
        Assert.False(shell.Navigate(MenuSection.Requests));
    }

    [Fact]
    public void S1_5_Signing_out_twice_records_one_event_and_stays_on_the_login_window()
    {
        var session = new Session();
        session.SignIn(Mechanic);
        var audit = new FakeAudit();
        var shell = new ShellViewModel(session, new FakeNavigator(), audit);

        shell.SignOut();
        shell.SignOut();

        Assert.Single(audit.Events);
        Assert.False(session.IsSignedIn);
    }

    [Fact]
    public void S1_1_Choosing_a_menu_entry_opens_its_section()
    {
        var session = new Session();
        session.SignIn(new User(2, "boss", "Boss", Role.Admin, true, DateTimeOffset.UnixEpoch));
        var shell = new ShellViewModel(session, new FakeNavigator(), new FakeAudit());
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Null(shell.SelectedEntry);

        shell.SelectedEntry = shell.Menu.Single(m => m.Section == MenuSection.Users);

        Assert.Equal(MenuSection.Users, shell.CurrentSection);
        Assert.Equal(MenuSection.Users, shell.SelectedEntry!.Section);
        Assert.Contains("SelectedEntry", changed);
        shell.SelectedEntry = null;
        Assert.Equal(MenuSection.Users, shell.CurrentSection);
    }

    [Theory]
    [InlineData(Role.Mechanic, false)]
    [InlineData(Role.Admin, true)]
    public void S5_9_Both_roles_get_the_vehicles_and_history_entries_and_only_the_admin_gets_the_management_ones(Role role, bool admin)
    {
        var session = new Session();
        session.SignIn(new User(1, "someone", "Someone", role, true, DateTimeOffset.UnixEpoch));
        var shell = new ShellViewModel(session, new FakeNavigator(), new FakeAudit());

        var sections = shell.Menu.Select(m => m.Section).ToArray();

        Assert.Contains(MenuSection.Vehicles, sections);
        Assert.Contains(MenuSection.History, sections);
        Assert.Equal(admin, sections.Contains(MenuSection.Users));
        Assert.Equal(admin, sections.Contains(MenuSection.Categories));
    }
}
