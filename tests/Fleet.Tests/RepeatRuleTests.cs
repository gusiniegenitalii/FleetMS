using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class RepeatRuleTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static async Task<IReadOnlyList<RepeatInfo>> Repeating(FleetStore store, Vehicle car) =>
        (await store.GetVehicleCard(car.Id, Now))!.Repeating;

    [Fact]
    public void S5_2_The_rule_needs_three_requests_in_a_window_of_90_days_ending_now()
    {
        Assert.False(RepeatRule.IsRepeating(2));
        Assert.True(RepeatRule.IsRepeating(3));
        Assert.True(RepeatRule.IsRepeating(10));
        Assert.Equal(Now.AddDays(-90), RepeatRule.WindowStart(Now));
    }

    [Fact]
    public async Task S5_2_Two_requests_give_no_repeat_and_three_give_one()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var car = await Seeder.Car(store);
        var brakes = await Seeder.Cat(store);
        await Seeder.Add(store, car, brakes, Now.AddDays(-10));
        await Seeder.Add(store, car, brakes, Now.AddDays(-20));
        Assert.Empty(await Repeating(store, car));

        await Seeder.Add(store, car, brakes, Now.AddDays(-30));

        var repeat = Assert.Single(await Repeating(store, car));
        Assert.Equal((brakes.Id, "Brakes", 3), (repeat.CategoryId, repeat.CategoryName, repeat.Count));
    }

    [Fact]
    public async Task S5_2_Exactly_90_days_ago_counts_and_one_second_more_does_not()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var included = await Seeder.Car(store, "1");
        var excluded = await Seeder.Car(store, "2");
        var brakes = await Seeder.Cat(store);
        foreach (var car in new[] { included, excluded })
        {
            await Seeder.Add(store, car, brakes, Now.AddDays(-1));
            await Seeder.Add(store, car, brakes, Now.AddDays(-2));
        }

        await Seeder.Add(store, included, brakes, Now.AddDays(-90));
        await Seeder.Add(store, excluded, brakes, Now.AddDays(-90).AddSeconds(-1));

        Assert.Single(await Repeating(store, included));
        Assert.Empty(await Repeating(store, excluded));
    }

    [Fact]
    public async Task S5_2_Rejected_requests_are_not_counted()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Seeder.User(store);
        var car = await Seeder.Car(store);
        var brakes = await Seeder.Cat(store);
        var ids = new List<long>();
        for (var i = 1; i <= 3; i++)
        {
            ids.Add(await Seeder.Add(store, car, brakes, Now.AddDays(-i)));
        }

        await Seeder.Move(store, user, ids[0], Now, RequestStatus.Rejected);
        Assert.Empty(await Repeating(store, car));

        await Seeder.Add(store, car, brakes, Now.AddDays(-4));
        Assert.Equal(3, Assert.Single(await Repeating(store, car)).Count);
    }

    [Fact]
    public async Task S5_2_Other_categories_and_other_vehicles_are_counted_apart()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var first = await Seeder.Car(store, "1");
        var second = await Seeder.Car(store, "2");
        var brakes = await Seeder.Cat(store, "Brakes");
        var engine = await Seeder.Cat(store, "Engine");
        await Seeder.Add(store, first, brakes, Now.AddDays(-1));
        await Seeder.Add(store, first, brakes, Now.AddDays(-2));
        await Seeder.Add(store, first, engine, Now.AddDays(-3));
        await Seeder.Add(store, first, engine, Now.AddDays(-4));
        await Seeder.Add(store, second, brakes, Now.AddDays(-5));

        Assert.Empty(await Repeating(store, first));
        Assert.Empty(await Repeating(store, second));

        await Seeder.Add(store, second, brakes, Now.AddDays(-6));
        await Seeder.Add(store, second, brakes, Now.AddDays(-7));

        Assert.Empty(await Repeating(store, first));
        Assert.Equal(brakes.Id, Assert.Single(await Repeating(store, second)).CategoryId);
    }
}
