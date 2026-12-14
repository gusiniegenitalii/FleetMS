using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

// The database of release 1 is the one the first migration creates, so "the previous release" is a database that was filled
// by a store and closed. The settings file of release 1 is tests/Fleet.Tests/Fixtures/release-1/settings.json (read by the UI tests,
// which can reach the settings reader).
public class UpgradeTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SE_7_A_database_filled_by_the_previous_release_opens_with_the_current_one_without_losing_data()
    {
        await using var db = await StoreFixture.Create();
        long requestId;
        await using (var previous = await db.OpenStore())
        {
            var userId = await Seeder.User(previous, Role.Admin, "boss");
            var car = await Seeder.Car(previous, "17", 1200);
            var category = await Seeder.Cat(previous, "Brakes");
            requestId = await Seeder.Add(previous, car, category, Now.AddDays(-3), "noise");
            await Seeder.Close(previous, userId, requestId, Now.AddDays(-2));
        }

        await using var current = await db.OpenStore();

        Assert.Equal(1, await current.SchemaVersion());
        Assert.Equal(1, await current.CountUsers());
        var vehicle = Assert.Single(await current.ListVehicles(true));
        Assert.Equal("17", vehicle.FleetNumber);
        Assert.Equal(1200, vehicle.MileageKm);
        var card = await current.GetRequest(requestId);
        Assert.NotNull(card);
        Assert.Equal(RequestStatus.Closed, card!.Request.Status);
        Assert.Equal("noise", card.Request.Description);
        Assert.Single((await current.ListHistory(new HistoryFilter(null, null, null, true, 1), Now)).Items);
    }

    [Fact]
    public async Task SE_7_Opening_the_database_again_and_again_is_harmless_and_the_schema_version_stays()
    {
        await using var db = await StoreFixture.Create();
        for (var i = 0; i < 3; i++)
        {
            await using var store = await db.OpenStore();
            Assert.Equal(1, await store.SchemaVersion());
        }
    }

    [Fact]
    public void SE_7_The_settings_file_of_the_previous_release_is_part_of_the_repository()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "release-1", "settings.json");

        Assert.True(File.Exists(path));
        Assert.Contains("passwordProtected", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
