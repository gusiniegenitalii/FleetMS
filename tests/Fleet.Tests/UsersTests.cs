using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class UsersTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private const string Password = "correct horse battery";

    internal sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store)
        {
            _db = db;
            Store = store;
            Session = new Session();
            Audit = new FakeAudit();
            Users = new UsersViewModel(Session, store, new FakeClock(Start), Audit);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public FakeAudit Audit { get; }

        public UsersViewModel Users { get; }

        public static async Task<Rig> Create(Role? signedInAs = Role.Admin)
        {
            var db = await StoreFixture.Create();
            var rig = new Rig(db, await db.OpenStore());
            if (signedInAs is { } role)
            {
                var user = (await rig.Store.CreateUser(new NewUser("root", "Root", role), Passwords.Hash(Password), Start)).Value!;
                rig.Session.SignIn(user);
            }

            return rig;
        }

        public async Task<User> Add(string login, Role role = Role.Mechanic) =>
            (await Store.CreateUser(new NewUser(login, login, role), Passwords.Hash(Password), Start)).Value!;

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string Text(ErrorCode code) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));

    [Fact]
    public async Task S1_8_An_administrator_creates_a_user_who_can_sign_in()
    {
        await using var rig = await Rig.Create();

        var result = await rig.Users.Create("  New.User ", " New User ", Role.Mechanic, Password);

        Assert.True(result.Ok);
        var created = Assert.Single(rig.Users.Users, u => u.Login == "new.user");
        Assert.Equal("New User", created.DisplayName);
        Assert.Equal(Role.Mechanic, created.Role);
        Assert.True(created.IsActive);
        var credentials = (await rig.Store.FindCredentials("new.user"))!;
        Assert.True(Passwords.Verify(credentials.PasswordHash, Password));
        Assert.Contains(rig.Audit.Events, e => e.Event == "user.created" && e.UserId == rig.Session.User!.Id);
    }

    [Fact]
    public async Task S1_8_A_login_is_unique_after_folding()
    {
        await using var rig = await Rig.Create();
        await rig.Add("mech");

        var result = await rig.Users.Create("MECH", "Other", Role.Mechanic, Password);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCode.LoginTaken, result.Error);
        Assert.Equal(Text(ErrorCode.LoginTaken), rig.Users.ErrorText);
        Assert.Equal(2, await rig.Store.CountUsers());
    }

    [Theory]
    [InlineData("ab", false)]
    [InlineData("abc", true)]
    [InlineData("a.b_c-9", true)]
    [InlineData("a b c", false)]
    [InlineData("\u0430\u0431\u0432", false)]
    public async Task S1_8_Login_format_follows_the_rules(string login, bool valid)
    {
        await using var rig = await Rig.Create();

        var result = await rig.Users.Create(login, "Name", Role.Mechanic, Password);

        Assert.Equal(valid, result.Ok);
        if (!valid)
        {
            Assert.Equal(ErrorCode.LoginInvalid, result.Error);
        }
    }

    [Fact]
    public async Task S1_8_Login_and_password_lengths_are_checked_on_the_boundaries()
    {
        await using var rig = await Rig.Create();

        Assert.True((await rig.Users.Create(new string('a', 32), "Name", Role.Mechanic, new string('x', 12))).Ok);
        Assert.Equal(ErrorCode.LoginInvalid, (await rig.Users.Create(new string('b', 33), "Name", Role.Mechanic, Password)).Error);
        Assert.Equal(ErrorCode.PasswordTooShort, (await rig.Users.Create("short", "Name", Role.Mechanic, new string('x', 11))).Error);
        Assert.True((await rig.Users.Create("long", "Name", Role.Mechanic, new string('x', 128))).Ok);
        Assert.Equal(ErrorCode.PasswordTooLong, (await rig.Users.Create("toolong", "Name", Role.Mechanic, new string('x', 129))).Error);
        Assert.Equal(ErrorCode.DisplayNameRequired, (await rig.Users.Create("noname", " ", Role.Mechanic, Password)).Error);
        Assert.Equal(ErrorCode.RoleInvalid, (await rig.Users.Create("norole", "Name", null, Password)).Error);
        Assert.Equal(ErrorCode.RoleInvalid, (await rig.Users.Create("badrole", "Name", (Role)9, Password)).Error);
    }

    [Fact]
    public async Task S1_8_Name_and_role_can_be_edited_and_the_user_deactivated()
    {
        await using var rig = await Rig.Create();
        var user = await rig.Add("mech");

        Assert.True((await rig.Users.Edit(user.Id, " New Name ", Role.Admin)).Ok);
        var edited = (await rig.Store.GetUser(user.Id))!;
        Assert.Equal("New Name", edited.DisplayName);
        Assert.Equal(Role.Admin, edited.Role);

        Assert.True((await rig.Users.SetActive(user.Id, false)).Ok);
        Assert.True((await rig.Users.SetActive(user.Id, false)).Ok);
        Assert.False((await rig.Store.GetUser(user.Id))!.IsActive);
        Assert.True((await rig.Users.SetActive(user.Id, true)).Ok);
        Assert.True((await rig.Store.GetUser(user.Id))!.IsActive);
        Assert.Equal(ErrorCode.DisplayNameRequired, (await rig.Users.Edit(user.Id, string.Empty, Role.Admin)).Error);
        Assert.Equal(new[] { "user.updated", "user.active", "user.active", "user.active" }, rig.Audit.Events.Select(e => e.Event));
    }

    [Fact]
    public async Task S1_8_A_deactivated_user_cannot_sign_in()
    {
        await using var rig = await Rig.Create();
        var user = await rig.Add("mech");
        await rig.Users.SetActive(user.Id, false);
        var login = new LoginViewModel(rig.Store, new Session(), new LoginThrottle(), new FakeClock(Start), new FakeNavigator(), new FakeAudit()) { Login = "mech" };

        Assert.False(await login.SignIn(Password));

        Assert.Equal(Text(ErrorCode.LoginFailed), login.ErrorText);
    }

    [Fact]
    public async Task S1_8_The_last_active_administrator_cannot_be_deactivated_or_demoted()
    {
        await using var rig = await Rig.Create();
        var root = rig.Session.User!;

        var deactivate = await rig.Users.SetActive(root.Id, false);
        Assert.Equal(ErrorCode.LastAdmin, deactivate.Error);
        Assert.Equal(Text(ErrorCode.LastAdmin), rig.Users.ErrorText);
        var demote = await rig.Users.Edit(root.Id, "Root", Role.Mechanic);
        Assert.Equal(ErrorCode.LastAdmin, demote.Error);

        var unchanged = (await rig.Store.GetUser(root.Id))!;
        Assert.True(unchanged.IsActive);
        Assert.Equal(Role.Admin, unchanged.Role);
        Assert.Empty(rig.Audit.Events);

        var second = await rig.Add("second", Role.Admin);
        Assert.True((await rig.Users.SetActive(root.Id, false)).Ok);
        Assert.Equal(ErrorCode.LastAdmin, (await rig.Users.SetActive(second.Id, false)).Error);
    }

    [Fact]
    public async Task S1_8_A_new_password_replaces_the_old_one()
    {
        await using var rig = await Rig.Create();
        var user = await rig.Add("mech");

        Assert.True((await rig.Users.SetPassword(user.Id, "brand new password")).Ok);

        var hash = (await rig.Store.FindCredentials("mech"))!.PasswordHash;
        Assert.True(Passwords.Verify(hash, "brand new password"));
        Assert.False(Passwords.Verify(hash, Password));
        Assert.Equal(ErrorCode.PasswordTooShort, (await rig.Users.SetPassword(user.Id, "short")).Error);
        Assert.Contains(rig.Audit.Events, e => e.Event == "user.password");
    }

    [Fact]
    public async Task S1_8_Commands_for_a_missing_user_change_nothing_and_refresh_the_list()
    {
        await using var rig = await Rig.Create();

        Assert.False((await rig.Users.Edit(999, "Name", Role.Mechanic)).Ok);
        Assert.False((await rig.Users.SetActive(999, false)).Ok);
        Assert.False((await rig.Users.SetPassword(999, Password)).Ok);

        Assert.Empty(rig.Audit.Events);
        Assert.Single(rig.Users.Users);
    }

    [Fact]
    public async Task S1_8_A_second_command_while_one_is_running_is_ignored()
    {
        await using var rig = await Rig.Create();

        var first = rig.Users.Create("first", "First", Role.Mechanic, Password);
        var second = rig.Users.Create("second", "Second", Role.Mechanic, Password);

        Assert.True((await first).Ok);
        Assert.Equal(CommandResult.Ignored, await second);
        Assert.Equal(2, await rig.Store.CountUsers());
        Assert.False(rig.Users.IsBusy);
    }

    [Fact]
    public async Task S1_8_The_edit_dialog_reports_each_field_next_to_its_input()
    {
        await using var rig = await Rig.Create();
        var dialog = new UserEditViewModel(rig.Users, null) { Login = "a", DisplayName = " ", Role = null };

        Assert.True(dialog.IsNew);
        Assert.Equal(new[] { Role.Mechanic, Role.Admin }, dialog.Roles);
        Assert.False(await dialog.Save("short"));

        Assert.Equal(Text(ErrorCode.LoginInvalid), dialog.LoginError);
        Assert.Equal(Text(ErrorCode.DisplayNameRequired), dialog.DisplayNameError);
        Assert.Equal(Text(ErrorCode.RoleInvalid), dialog.RoleError);
        Assert.Equal(Text(ErrorCode.PasswordTooShort), dialog.PasswordError);
        Assert.Equal("a", dialog.Login);
        Assert.Equal(1, await rig.Store.CountUsers());
    }

    [Fact]
    public async Task S1_8_The_edit_dialog_creates_and_edits_users()
    {
        await using var rig = await Rig.Create();
        var create = new UserEditViewModel(rig.Users, null) { Login = "mech", DisplayName = "Mech", Role = Role.Mechanic };

        Assert.True(await create.Save(Password));
        var user = (await rig.Store.FindCredentials("mech"))!.User;

        var edit = new UserEditViewModel(rig.Users, user) { DisplayName = "Mechanic" };
        Assert.False(edit.IsNew);
        Assert.Equal("mech", edit.Login);
        Assert.Equal(Role.Mechanic, edit.Role);
        Assert.True(await edit.Save(null));
        Assert.Equal("Mechanic", (await rig.Store.GetUser(user.Id))!.DisplayName);

        var withPassword = new UserEditViewModel(rig.Users, user) { DisplayName = "Mechanic" };
        Assert.True(await withPassword.Save("a different password"));
        Assert.True(Passwords.Verify((await rig.Store.FindCredentials("mech"))!.PasswordHash, "a different password"));

        var badPassword = new UserEditViewModel(rig.Users, user) { DisplayName = "Mechanic" };
        Assert.False(await badPassword.Save("short"));
        Assert.Equal(Text(ErrorCode.PasswordTooShort), badPassword.PasswordError);
    }

    [Fact]
    public async Task S1_8_The_edit_dialog_shows_store_conflicts_on_the_right_field()
    {
        await using var rig = await Rig.Create();
        await rig.Add("taken");
        var duplicate = new UserEditViewModel(rig.Users, null) { Login = "TAKEN", DisplayName = "Dup", Role = Role.Mechanic };

        Assert.False(await duplicate.Save(Password));
        Assert.Equal(Text(ErrorCode.LoginTaken), duplicate.LoginError);

        var root = rig.Session.User!;
        var demote = new UserEditViewModel(rig.Users, root) { Role = Role.Mechanic };
        Assert.False(await demote.Save(null));
        Assert.Equal(Text(ErrorCode.LastAdmin), demote.RoleError);
        Assert.Equal(Role.Admin, (await rig.Store.GetUser(root.Id))!.Role);
    }

    [Fact]
    public async Task S1_8_The_dialog_offers_titled_roles_and_selects_the_current_one()
    {
        await using var rig = await Rig.Create();
        var dialog = new UserEditViewModel(rig.Users, rig.Session.User);
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal(new[] { Role.Mechanic, Role.Admin }, dialog.RoleOptions.Select(o => o.Role));
        Assert.All(dialog.RoleOptions, o => Assert.False(string.IsNullOrWhiteSpace(o.Title)));
        Assert.Equal(Role.Admin, dialog.SelectedRole!.Role);

        dialog.SelectedRole = dialog.RoleOptions[0];
        Assert.Equal(Role.Mechanic, dialog.Role);
        Assert.Contains("SelectedRole", changed);
        dialog.SelectedRole = null;
        Assert.Null(dialog.Role);
        Assert.NotEqual(new UserEditViewModel(rig.Users, null).PasswordLabel, dialog.PasswordLabel);
    }
}
