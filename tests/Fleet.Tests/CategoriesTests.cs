using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class CategoriesTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store, Session session)
        {
            _db = db;
            Store = store;
            Session = session;
            Categories = new CategoriesViewModel(session, store);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public CategoriesViewModel Categories { get; }

        public static async Task<Rig> Create(Role role)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            session.SignIn((await store.CreateUser(new NewUser("root", "Root", role), "hash", Start)).Value!);
            return new Rig(db, store, session);
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string Text(ErrorCode code) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));

    [Fact]
    public async Task S2_10_An_administrator_creates_renames_and_deactivates_categories()
    {
        await using var rig = await Rig.Create(Role.Admin);

        Assert.True((await rig.Categories.Create("  Brakes ")).Ok);
        var created = Assert.Single(rig.Categories.Items);
        Assert.Equal("Brakes", created.Name);
        Assert.True(created.IsActive);

        Assert.True((await rig.Categories.Rename(created.Id, "Brake system")).Ok);
        Assert.True((await rig.Categories.Rename(created.Id, "Brake system")).Ok);
        Assert.Equal("Brake system", Assert.Single(rig.Categories.Items).Name);

        Assert.True((await rig.Categories.SetActive(created.Id, false)).Ok);
        Assert.True((await rig.Categories.SetActive(created.Id, false)).Ok);
        Assert.False(Assert.Single(rig.Categories.Items).IsActive);
        Assert.True((await rig.Categories.SetActive(created.Id, true)).Ok);
        Assert.True(Assert.Single(rig.Categories.Items).IsActive);
    }

    [Fact]
    public async Task S2_10_A_name_is_unique_after_folding()
    {
        await using var rig = await Rig.Create(Role.Admin);
        await rig.Categories.Create("Brakes");
        await rig.Categories.Create("Engine");
        var engine = rig.Categories.Items.Single(c => c.Name == "Engine");

        var duplicate = await rig.Categories.Create("BRAKES");
        var rename = await rig.Categories.Rename(engine.Id, "brakes");

        Assert.Equal(ErrorCode.CategoryTaken, duplicate.Error);
        Assert.Equal(ErrorCode.CategoryTaken, rename.Error);
        Assert.Equal(Text(ErrorCode.CategoryTaken), rig.Categories.NameError);
        Assert.Equal(string.Empty, rig.Categories.ErrorText);
        Assert.Equal(2, rig.Categories.Items.Count);
        Assert.Equal("Engine", (await rig.Store.GetCategory(engine.Id))!.Name);
    }

    [Fact]
    public async Task S2_10_The_name_is_required_and_limited_to_fifty_code_points()
    {
        await using var rig = await Rig.Create(Role.Admin);
        var emoji = "\U0001F600";

        Assert.Equal(ErrorCode.CategoryNameRequired, (await rig.Categories.Create("  ")).Error);
        Assert.Equal(ErrorCode.CategoryNameRequired, (await rig.Categories.Create(null)).Error);
        Assert.True((await rig.Categories.Create(string.Concat(Enumerable.Repeat(emoji, 50)))).Ok);
        Assert.Equal(ErrorCode.CategoryNameTooLong, (await rig.Categories.Create(string.Concat(Enumerable.Repeat(emoji, 51)))).Error);
        var id = rig.Categories.Items[0].Id;
        Assert.Equal(ErrorCode.CategoryNameRequired, (await rig.Categories.Rename(id, " ")).Error);
        Assert.Equal(ErrorCode.CategoryNameTooLong, (await rig.Categories.Rename(id, new string('x', 51))).Error);
        Assert.Single(rig.Categories.Items);
    }

    [Fact]
    public async Task S2_10_Commands_for_a_missing_category_change_nothing()
    {
        await using var rig = await Rig.Create(Role.Admin);

        Assert.Equal(CommandResult.Ignored, await rig.Categories.Rename(999, "Name"));
        Assert.Equal(CommandResult.Ignored, await rig.Categories.SetActive(999, false));
        Assert.Empty(rig.Categories.Items);
        Assert.False(rig.Categories.IsBusy);
    }

    [Fact]
    public async Task S2_10_A_second_command_while_one_is_running_is_ignored()
    {
        await using var rig = await Rig.Create(Role.Admin);

        var first = rig.Categories.Create("First");
        var second = rig.Categories.Create("Second");

        Assert.True((await first).Ok);
        Assert.Equal(CommandResult.Ignored, await second);
        Assert.Single(rig.Categories.Items);
    }

    [Fact]
    public async Task S2_11_A_mechanic_cannot_manage_categories()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var existing = (await rig.Store.CreateCategory("Brakes")).Value!;

        Assert.Equal(CommandResult.Ignored, await rig.Categories.Refresh());
        Assert.Equal(CommandResult.Ignored, await rig.Categories.Create("Engine"));
        Assert.Equal(CommandResult.Ignored, await rig.Categories.Rename(existing.Id, "Other"));
        Assert.Equal(CommandResult.Ignored, await rig.Categories.SetActive(existing.Id, false));

        var unchanged = (await rig.Store.GetCategory(existing.Id))!;
        Assert.Equal("Brakes", unchanged.Name);
        Assert.True(unchanged.IsActive);
        Assert.Single(await rig.Store.ListCategories(true));
        Assert.Empty(rig.Categories.Items);
    }
}
