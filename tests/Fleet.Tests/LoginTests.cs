using System.Reflection;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Fleet.Tests;

public class LoginTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private const string Password = "correct horse battery";

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store)
        {
            _db = db;
            Store = store;
            Session = new Session();
            Clock = new FakeClock(Start);
            Navigator = new FakeNavigator();
            Audit = new FakeAudit();
            Throttle = new LoginThrottle();
            Login = new LoginViewModel(store, Session, Throttle, Clock, Navigator, Audit);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public FakeClock Clock { get; }

        public FakeNavigator Navigator { get; }

        public FakeAudit Audit { get; }

        public LoginThrottle Throttle { get; }

        public LoginViewModel Login { get; }

        public int Cleared { get; set; }

        public static async Task<Rig> Create()
        {
            var db = await StoreFixture.Create();
            var rig = new Rig(db, await db.OpenStore());
            rig.Login.PasswordCleared += (_, _) => rig.Cleared++;
            return rig;
        }

        public async Task<User> AddUser(string login, Role role = Role.Mechanic, bool active = true)
        {
            var user = (await Store.CreateUser(new NewUser(login, login, role), Passwords.Hash(Password), Start)).Value!;
            if (!active)
            {
                user = (await Store.SetUserActive(user.Id, false)).Value!;
            }

            return user;
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string Text(ErrorCode code) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));

    [Fact]
    public async Task S1_1_The_right_login_and_password_open_the_main_window()
    {
        await using var rig = await Rig.Create();
        var user = await rig.AddUser("boss", Role.Admin);
        rig.Login.Login = "  BOSS ";

        var ok = await rig.Login.SignIn(Password);

        Assert.True(ok);
        Assert.Equal(user.Id, rig.Session.User!.Id);
        Assert.Equal(Role.Admin, rig.Session.User.Role);
        Assert.Equal(new[] { WindowKind.Main }, rig.Navigator.Shown);
        Assert.Equal(new[] { WindowKind.Main }, rig.Navigator.KeptOpen);
        Assert.Equal(("login.ok", (long?)user.Id), Assert.Single(rig.Audit.Events));
        Assert.Equal(string.Empty, rig.Login.ErrorText);
    }

    [Fact]
    public async Task S1_1_The_command_signs_in_with_the_password_it_is_given()
    {
        await using var rig = await Rig.Create();
        await rig.AddUser("mech");
        rig.Login.Login = "mech";

        await rig.Login.SignInCommand.ExecuteAsync(Password);

        Assert.True(rig.Session.IsSignedIn);
        rig.Session.SignOut();
        await rig.Login.SignInCommand.ExecuteAsync(null);
        Assert.False(rig.Session.IsSignedIn);
        Assert.Equal(Text(ErrorCode.PasswordRequired), rig.Login.ErrorText);
    }

    [Fact]
    public async Task S1_2_A_wrong_login_a_wrong_password_and_an_inactive_user_look_the_same()
    {
        await using var rig = await Rig.Create();
        await rig.AddUser("boss", Role.Admin);
        await rig.AddUser("off", active: false);
        var expected = Text(ErrorCode.LoginFailed);

        rig.Login.Login = "nobody";
        Assert.False(await rig.Login.SignIn(Password));
        Assert.Equal(expected, rig.Login.ErrorText);

        rig.Login.Login = "boss";
        Assert.False(await rig.Login.SignIn("wrong password here"));
        Assert.Equal(expected, rig.Login.ErrorText);

        rig.Login.Login = "off";
        Assert.False(await rig.Login.SignIn(Password));
        Assert.Equal(expected, rig.Login.ErrorText);

        Assert.False(rig.Session.IsSignedIn);
        Assert.Empty(rig.Navigator.Shown);
        Assert.Equal(3, rig.Cleared);
    }

    [Fact]
    public async Task S1_3_An_empty_login_or_password_is_reported_and_the_login_text_stays()
    {
        await using var rig = await Rig.Create();
        await rig.AddUser("boss", Role.Admin);

        rig.Login.Login = "   ";
        Assert.False(await rig.Login.SignIn(Password));
        Assert.Equal(Text(ErrorCode.LoginRequired), rig.Login.ErrorText);
        Assert.Equal("   ", rig.Login.Login);
        Assert.Equal(1, rig.Cleared);

        rig.Login.Login = "boss";
        Assert.False(await rig.Login.SignIn(string.Empty));
        Assert.Equal(Text(ErrorCode.PasswordRequired), rig.Login.ErrorText);
        Assert.Equal("boss", rig.Login.Login);
        Assert.Equal(2, rig.Cleared);
        Assert.Empty(rig.Audit.Events);
    }

    [Fact]
    public async Task S1_4_Five_failures_block_the_login_until_the_clock_moves_on()
    {
        await using var rig = await Rig.Create();
        await rig.AddUser("boss", Role.Admin);
        await rig.AddUser("mech");
        rig.Login.Login = "boss";
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await rig.Login.SignIn("wrong password here"));
        }

        Assert.False(await rig.Login.SignIn(Password));
        Assert.Equal(Text(ErrorCode.LoginThrottled), rig.Login.ErrorText);

        rig.Login.Login = "mech";
        Assert.True(await rig.Login.SignIn(Password));
        rig.Session.SignOut();

        rig.Login.Login = "boss";
        rig.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.True(await rig.Login.SignIn(Password));
    }

    [Fact]
    public async Task S1_11_The_settings_window_can_be_opened_from_the_login_window()
    {
        await using var rig = await Rig.Create();

        rig.Login.OpenSettings();

        Assert.Equal(new[] { WindowKind.Settings }, rig.Navigator.Shown);
    }

    [Fact]
    public async Task S1_5_The_session_can_be_signed_out_and_checks_permissions()
    {
        await using var rig = await Rig.Create();
        var user = await rig.AddUser("mech");
        Assert.False(rig.Session.Can(PermissionAction.ViewRequests));

        rig.Session.SignIn(user);
        Assert.True(rig.Session.Can(PermissionAction.ViewRequests));
        Assert.False(rig.Session.Can(PermissionAction.ManageUsers));

        rig.Session.SignOut();
        Assert.False(rig.Session.IsSignedIn);
        Assert.Null(rig.Session.User);
        Assert.False(rig.Session.Can(PermissionAction.ViewRequests));
        Assert.Throws<ArgumentNullException>(() => rig.Session.SignIn(null!));
    }

    [Fact]
    public async Task S1_6_The_first_administrator_is_created_only_in_an_empty_table()
    {
        await using var rig = await Rig.Create();
        var first = new FirstRunViewModel(rig.Store, rig.Clock, rig.Navigator, rig.Audit) { Login = " Boss ", DisplayName = "Boss" };

        Assert.True(await first.Create(Password));

        var users = await rig.Store.ListUsers();
        var created = Assert.Single(users);
        Assert.Equal("boss", created.Login);
        Assert.Equal(Role.Admin, created.Role);
        Assert.Equal(WindowKind.Login, rig.Navigator.Shown[^1]);
        Assert.Contains(rig.Audit.Events, e => e.Event == "user.created" && e.UserId == created.Id);

        var again = new FirstRunViewModel(rig.Store, rig.Clock, rig.Navigator, rig.Audit) { Login = "second", DisplayName = "Second" };
        Assert.False(await again.Create(Password));
        Assert.Single(await rig.Store.ListUsers());
    }

    [Fact]
    public async Task S1_6_Every_invalid_field_is_reported_next_to_its_input()
    {
        await using var rig = await Rig.Create();
        var cleared = 0;
        var model = new FirstRunViewModel(rig.Store, rig.Clock, rig.Navigator, rig.Audit) { Login = "a", DisplayName = " " };
        model.PasswordCleared += (_, _) => cleared++;

        Assert.False(await model.Create("short"));

        Assert.Equal(Text(ErrorCode.LoginInvalid), model.LoginError);
        Assert.Equal(Text(ErrorCode.DisplayNameRequired), model.DisplayNameError);
        Assert.Equal(Text(ErrorCode.PasswordTooShort), model.PasswordError);
        Assert.Equal(1, cleared);
        Assert.Equal(0, await rig.Store.CountUsers());

        model.Login = "boss";
        model.DisplayName = new string('x', 101);
        Assert.False(await model.Create(new string('x', 129)));
        Assert.Equal(string.Empty, model.LoginError);
        Assert.Equal(Text(ErrorCode.DisplayNameTooLong), model.DisplayNameError);
        Assert.Equal(Text(ErrorCode.PasswordTooLong), model.PasswordError);
    }

    [Fact]
    public async Task S1_6_A_login_taken_in_a_race_is_reported_on_the_login_field()
    {
        await using var rig = await Rig.Create();
        await rig.AddUser("boss", Role.Mechanic);
        var racing = DispatchProxy.Create<IFleetStore, OverrideProxy>();
        var proxy = (OverrideProxy)(object)racing;
        proxy.Target = rig.Store;
        proxy.Overrides["CountUsers"] = _ => Task.FromResult(0);
        var model = new FirstRunViewModel(racing, rig.Clock, rig.Navigator, rig.Audit) { Login = "boss", DisplayName = "Boss" };
        var cleared = 0;
        model.PasswordCleared += (_, _) => cleared++;

        Assert.False(await model.Create(Password));

        Assert.Equal(Text(ErrorCode.LoginTaken), model.LoginError);
        Assert.Equal(1, cleared);
        Assert.Equal(Role.Mechanic, Assert.Single(await rig.Store.ListUsers()).Role);
        Assert.Empty(rig.Audit.Events);
    }

    public class OverrideProxy : DispatchProxy
    {
        public IFleetStore Target { get; set; } = null!;

        public Dictionary<string, Func<object?[]?, object?>> Overrides { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (Overrides.TryGetValue(targetMethod!.Name, out var replacement))
            {
                return replacement(args);
            }

            try
            {
                return targetMethod.Invoke(Target, args);
            }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException!;
            }
        }
    }

    [Fact]
    public async Task S1_12_The_audit_log_holds_events_and_user_ids_but_never_the_typed_secrets()
    {
        await using var rig = await Rig.Create();
        var user = await rig.AddUser("boss", Role.Admin);
        var sink = new CollectingSink();
        var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        var model = new LoginViewModel(rig.Store, rig.Session, rig.Throttle, rig.Clock, rig.Navigator, new SerilogAuditLog(logger));

        model.Login = "secret-login-value";
        await model.SignIn("secret-password-value");
        model.Login = "boss";
        await model.SignIn("another-secret-value");
        await model.SignIn(Password);

        var text = sink.Text;
        Assert.Contains("login.failed", text, StringComparison.Ordinal);
        Assert.Contains("login.ok", text, StringComparison.Ordinal);
        Assert.Contains($"\"UserId\":{user.Id}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-login-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-password-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain("another-secret-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
    }

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly System.Text.StringBuilder _text = new();

        public string Text => _text.ToString();

        public void Emit(LogEvent logEvent)
        {
            using var writer = new StringWriter(_text);
            new CompactJsonFormatter().Format(logEvent, writer);
        }
    }
}
