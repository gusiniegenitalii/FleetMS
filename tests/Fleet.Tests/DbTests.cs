using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class DbTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task S0A_3_Empty_database_gets_the_schema_and_version_one()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        Assert.Equal(1, await store.SchemaVersion());
        Assert.True(await store.Ping());
        Assert.Equal(0, await store.CountUsers());
    }

    [Fact]
    public async Task S0A_3_Reopening_changes_nothing_and_keeps_the_data()
    {
        await using var db = await StoreFixture.Create();
        await using (var first = await db.OpenStore())
        {
            var created = await first.CreateUser(new NewUser("boss", "Boss", Role.Admin), "hash", Now);
            Assert.Equal(StoreStatus.Ok, created.Status);
        }

        await using var second = await db.OpenStore();
        Assert.Equal(1, await second.SchemaVersion());
        Assert.Equal(1, await second.CountUsers());
        Assert.Equal("boss", (await second.ListUsers())[0].Login);
    }

    [Fact]
    public async Task S0A_3_Database_with_an_unknown_migration_does_not_open_and_names_it()
    {
        await using var db = await StoreFixture.Create();
        await using (var store = await db.OpenStore())
        {
            Assert.Equal(1, await store.SchemaVersion());
        }

        const string future = "99991231235959_FromTheFuture";
        await db.ExecuteAsync($"INSERT INTO \"__EFMigrationsHistory\" SELECT '{future}', '10.0.15'");

        var error = await Assert.ThrowsAsync<FleetStoreException>(() => FleetStore.Open(db.ConnectionString, db.Schema));
        Assert.Equal(ErrorCode.SchemaNewer, error.Code);
        Assert.Contains(future, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S0A_3_Two_clients_can_open_the_same_empty_database_at_once()
    {
        await using var db = await StoreFixture.Create();
        var opens = await Task.WhenAll(db.OpenStore(), db.OpenStore());
        try
        {
            Assert.Equal(1, await opens[0].SchemaVersion());
            Assert.Equal(1, await opens[1].SchemaVersion());
        }
        finally
        {
            foreach (var store in opens)
            {
                await store.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task SE_6_The_about_window_shows_the_version_of_the_application_and_of_the_schema()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var model = new AboutViewModel(new AppState { Store = store });

        await model.Load();

        Assert.Contains(AppInfo.Version, model.VersionText, StringComparison.Ordinal);
        Assert.DoesNotContain('+', AppInfo.Version);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.About_Schema, ("schema", "1")), model.SchemaText);
    }

    [Fact]
    public async Task SE_6_The_about_window_without_a_database_says_the_schema_is_unknown()
    {
        var model = new AboutViewModel(new AppState());

        await model.Load();

        var unknown = Translator.T(Locale.Ru, MessageKey.About_Schema, ("schema", Translator.T(Locale.Ru, MessageKey.About_SchemaUnknown)));
        Assert.Equal(unknown, model.SchemaText);
    }

    [Fact]
    public async Task SE_6_A_database_newer_than_the_application_is_reported_and_not_used()
    {
        await using var db = await StoreFixture.Create();
        await using (await db.OpenStore())
        {
        }

        await db.ExecuteAsync("INSERT INTO \"__EFMigrationsHistory\" SELECT '99991231235959_FromTheFuture', '10.0.15'");
        var state = new AppState();
        var settings = Builders.ValidSettings();
        var store = new FakeSettingsStore
        {
            Next = new SettingsLoad(SettingsLoadStatus.Ok, settings with { Database = settings.Database with { PasswordProtected = new FakeProtector().Protect("pw") } }),
        };
        var navigator = new FakeNavigator();
        var flow = new StartupFlow(store, new FakeProtector(), async _ => await FleetStore.Open(db.ConnectionString, db.Schema), navigator, state);

        var result = await flow.Run();

        Assert.Equal(new StartupResult(StartupStep.Settings, ErrorCode.SchemaNewer), result);
        Assert.Null(state.Store);
        Assert.Equal(new[] { WindowKind.Settings }, navigator.Shown);
    }
}
