using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class SeedTests
{
    private static readonly MessageKey[] CategoryKeys =
    {
        MessageKey.Seed_Category_Engine,
        MessageKey.Seed_Category_Transmission,
        MessageKey.Seed_Category_Brakes,
        MessageKey.Seed_Category_Suspension,
        MessageKey.Seed_Category_Electrics,
        MessageKey.Seed_Category_Body,
        MessageKey.Seed_Category_Other,
    };

    private static List<string> Names() =>
        CategoryKeys.Select(key => Translator.T(Locale.Ru, key)).ToList();

    [Fact]
    public async Task S0A_9_Empty_table_gets_seven_default_categories()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();

        Assert.Equal(7, await Seed.EnsureCategories(store, Names()));

        var categories = await store.ListCategories(true);
        Assert.Equal(7, categories.Count);
        Assert.All(categories, c => Assert.True(c.IsActive));
    }

    [Fact]
    public async Task S0A_9_Running_the_seed_again_writes_nothing()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await Seed.EnsureCategories(store, Names());

        Assert.Equal(0, await Seed.EnsureCategories(store, Names()));
        Assert.Equal(7, (await store.ListCategories(true)).Count);
    }

    [Fact]
    public async Task S0A_9_A_table_with_any_category_is_left_alone()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await store.CreateCategory("Own");

        Assert.Equal(0, await Seed.EnsureCategories(store, Names()));

        var categories = await store.ListCategories(true);
        Assert.Single(categories);
        Assert.Equal("Own", categories[0].Name);
    }
}
