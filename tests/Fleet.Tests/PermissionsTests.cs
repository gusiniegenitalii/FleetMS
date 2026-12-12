using Fleet.Core;
using Fleet.Presentation;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class PermissionsTests
{
    [Theory]
    [InlineData(PermissionAction.ViewRequests, true, true)]
    [InlineData(PermissionAction.ChangeRequestStatus, true, false)]
    [InlineData(PermissionAction.ViewVehicles, true, true)]
    [InlineData(PermissionAction.UpdateVehicleUsage, true, true)]
    [InlineData(PermissionAction.ManageVehicles, false, true)]
    [InlineData(PermissionAction.ManageCategories, false, true)]
    [InlineData(PermissionAction.ViewReports, true, true)]
    [InlineData(PermissionAction.RunImport, true, true)]
    [InlineData(PermissionAction.ViewNotifications, true, true)]
    [InlineData(PermissionAction.ManageUsers, false, true)]
    [InlineData(PermissionAction.ManageSettings, false, true)]
    public void S1_9_Matrix_matches_the_contract(PermissionAction action, bool mechanic, bool admin)
    {
        Assert.Equal(mechanic, Permissions.Can(Role.Mechanic, action));
        Assert.Equal(admin, Permissions.Can(Role.Admin, action));
    }

    [Fact]
    public void S1_9_Every_action_has_a_row_in_the_matrix_test() =>
        Assert.Equal(11, Enum.GetValues<PermissionAction>().Length);

    [Fact]
    public void S1_9_Unknown_role_and_action_are_denied()
    {
        Assert.False(Permissions.Can((Role)9, PermissionAction.ViewRequests));
        Assert.False(Permissions.Can(Role.Admin, (PermissionAction)99));
    }

    [Fact]
    public async Task S1_9_Commands_run_by_a_role_without_the_right_change_nothing()
    {
        await using var rig = await UsersTests.Rig.Create(Role.Mechanic);
        var victim = await rig.Add("victim");

        Assert.Equal(CommandResult.Ignored, await rig.Users.Refresh());
        Assert.Equal(CommandResult.Ignored, await rig.Users.Create("evil", "Evil", Role.Admin, "correct horse battery"));
        Assert.Equal(CommandResult.Ignored, await rig.Users.Edit(victim.Id, "Hacked", Role.Admin));
        Assert.Equal(CommandResult.Ignored, await rig.Users.SetActive(victim.Id, false));
        Assert.Equal(CommandResult.Ignored, await rig.Users.SetPassword(victim.Id, "hacked password!"));

        Assert.Equal(2, await rig.Store.CountUsers());
        var unchanged = (await rig.Store.GetUser(victim.Id))!;
        Assert.Equal("victim", unchanged.DisplayName);
        Assert.Equal(Role.Mechanic, unchanged.Role);
        Assert.True(unchanged.IsActive);
        Assert.Empty(rig.Audit.Events);
        Assert.Empty(rig.Users.Users);
    }

    [Fact]
    public async Task S1_9_A_signed_out_session_runs_no_command()
    {
        await using var rig = await UsersTests.Rig.Create(signedInAs: null);

        Assert.Equal(CommandResult.Ignored, await rig.Users.Create("evil", "Evil", Role.Admin, "correct horse battery"));
        Assert.Equal(0, await rig.Store.CountUsers());
    }

    [Theory]
    [InlineData(Role.Mechanic, false)]
    [InlineData(Role.Admin, true)]
    public void S2_11_Only_the_administrator_has_the_categories_section_in_the_menu(Role role, bool expected)
    {
        var session = new Session();
        var shell = new ShellViewModel(session, new FakeNavigator(), new FakeAudit());
        session.SignIn(new User(1, "u", "U", role, true, DateTimeOffset.UnixEpoch));

        Assert.Equal(expected, shell.Menu.Any(m => m.Section == MenuSection.Categories));
        Assert.Equal(expected, shell.Navigate(MenuSection.Categories));
    }

    [Fact]
    public void S1_9_The_menu_shows_only_the_sections_of_the_role()
    {
        var session = new Session();
        var shell = new ShellViewModel(session, new FakeNavigator(), new FakeAudit());
        Assert.Empty(shell.Menu);
        Assert.Equal(string.Empty, shell.UserName);
        Assert.False(shell.Navigate(MenuSection.Requests));

        session.SignIn(new User(1, "mech", "Mech", Role.Mechanic, true, DateTimeOffset.UnixEpoch));
        Assert.Equal(
            new[] { MenuSection.Requests, MenuSection.Vehicles, MenuSection.History, MenuSection.Notifications, MenuSection.Analytics, MenuSection.Import },
            shell.Menu.Select(m => m.Section));
        Assert.All(shell.Menu, m => Assert.False(string.IsNullOrWhiteSpace(m.Title)));
        Assert.Equal("Mech", shell.UserName);
        Assert.False(shell.Navigate(MenuSection.Users));
        Assert.False(shell.Navigate(MenuSection.Categories));
        Assert.False(shell.Navigate((MenuSection)99));
        Assert.Null(shell.CurrentSection);
        Assert.True(shell.Navigate(MenuSection.Requests));
        Assert.Equal(MenuSection.Requests, shell.CurrentSection);

        session.SignIn(new User(2, "boss", "Boss", Role.Admin, true, DateTimeOffset.UnixEpoch));
        Assert.Equal(Enum.GetValues<MenuSection>().Where(s => s != MenuSection.Categories).Append(MenuSection.Categories).OrderBy(s => s), shell.Menu.Select(m => m.Section));
        Assert.True(shell.Navigate(MenuSection.Users));
    }
}
