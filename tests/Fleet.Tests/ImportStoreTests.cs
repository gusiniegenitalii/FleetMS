using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class ImportStoreTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly Instant Reported = new(2026, 8, 2, 6, 30, 0, TimeSpan.Zero);

    private static async Task<(Vehicle Car, Category Category)> Basics(FleetStore store) =>
        ((await store.CreateVehicle(new VehicleInput("31", "A1", "Make", "Model", null, null), Now)).Value!,
         (await store.CreateCategory("Brakes")).Value!);

    private static ImportedRequest Row(string key, long vehicleId, long categoryId) =>
        new(key, 2, vehicleId, categoryId, "Does not stop", Urgency.Medium, null, Reported);

    private static async Task<int> Total(FleetStore store) =>
        (await store.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Total;

    [Fact]
    public async Task S3_9_Import_creates_new_requests_with_the_form_time_and_a_first_history_entry()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (car, category) = await Basics(store);

        var result = await store.InsertImported(new[] { Row("a", car.Id, category.Id) }, Now);

        Assert.Equal(new InsertResult(1, 0), result);
        var page = await store.ListRequests(new RequestFilter(null, false, null, null, null, 1));
        var row = Assert.Single(page.Items);
        Assert.Equal(RequestStatus.New, row.Status);
        Assert.Equal(Reported, row.CreatedAt);
        var details = (await store.GetRequest(row.Id))!;
        Assert.Equal(Now, details.Request.ImportedAt);
        var change = Assert.Single(details.Changes);
        Assert.Null(change.FromStatus);
        Assert.Equal(RequestStatus.New, change.ToStatus);
        Assert.Equal(Reported, change.At);
        Assert.Null(change.UserId);
    }

    [Fact]
    public async Task S3_9_The_same_rows_again_create_nothing_and_are_all_skipped()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (car, category) = await Basics(store);
        var rows = new[] { Row("a", car.Id, category.Id), Row("b", car.Id, category.Id), Row("c", car.Id, category.Id) };
        await store.InsertImported(rows, Now);

        var again = await store.InsertImported(rows, Now);

        Assert.Equal(new InsertResult(0, 3), again);
        Assert.Equal(3, await Total(store));
    }

    [Fact]
    public async Task S3_9_A_failure_in_the_middle_rolls_back_the_whole_batch_and_a_repeat_loads_it_all()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (car, category) = await Basics(store);
        var broken = new[] { Row("a", car.Id, category.Id), Row("b", 999_999, category.Id), Row("c", car.Id, category.Id) };

        await Assert.ThrowsAnyAsync<Exception>(() => store.InsertImported(broken, Now));

        Assert.Equal(0, await Total(store));
        var fixedRows = new[] { Row("a", car.Id, category.Id), Row("b", car.Id, category.Id), Row("c", car.Id, category.Id) };
        var repeat = await store.InsertImported(fixedRows, Now);
        Assert.Equal(new InsertResult(3, 0), repeat);
        Assert.Equal(3, await Total(store));
    }

    [Fact]
    public async Task S3_10_Two_imports_at_the_same_time_create_each_request_once()
    {
        await using var db = await StoreFixture.Create();
        await using var first = await db.OpenStore();
        await using var second = await db.OpenStore();
        var (car, category) = await Basics(first);
        var rows = Enumerable.Range(1, 20).Select(i => Row("k" + i, car.Id, category.Id)).ToList();

        var results = await Task.WhenAll(first.InsertImported(rows, Now), second.InsertImported(rows, Now));

        Assert.Equal(20, results.Sum(r => r.Inserted));
        Assert.Equal(20, results.Sum(r => r.Skipped));
        Assert.Equal(20, await Total(first));
    }
}
