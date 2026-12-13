using System.Globalization;
using Fleet.Core;
using Fleet.Data;

namespace Fleet.Tests.Helpers;

// Puts vehicles, categories, users and requests into a store for the tests of the card and the history.
public static class Seeder
{
    private static int _counter;

    public static async Task<long> User(FleetStore store, Role role = Role.Mechanic, string login = "mech") =>
        (await store.CreateUser(new NewUser(login, "User " + login, role), "hash", new Instant(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))).Value!.Id;

    public static async Task<Vehicle> Car(FleetStore store, string number = "31", int? mileage = null, DateOnly? lastService = null) =>
        (await store.CreateVehicle(new VehicleInput(number, "P" + number, "Make", "Model", mileage, lastService), new Instant(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))).Value!;

    public static async Task<Category> Cat(FleetStore store, string name = "Brakes") => (await store.CreateCategory(name)).Value!;

    // Adds a request created at the given time and returns its id.
    public static async Task<long> Add(FleetStore store, Vehicle car, Category category, Instant createdAt, string? description = null, Urgency urgency = Urgency.Medium)
    {
        var text = description ?? "seed" + Interlocked.Increment(ref _counter).ToString("D6", CultureInfo.InvariantCulture);
        var before = await AllIds(store);
        await store.InsertImported(new[] { new ImportedRequest(Guid.NewGuid().ToString("N"), 2, car.Id, category.Id, text, urgency, null, createdAt) }, createdAt);
        return (await AllIds(store)).Except(before).Single();
    }

    private static async Task<HashSet<long>> AllIds(FleetStore store)
    {
        var ids = new HashSet<long>();
        var number = 1;
        int pages;
        do
        {
            var page = await store.ListRequests(new RequestFilter(null, false, null, null, null, number));
            ids.UnionWith(page.Items.Select(r => r.Id));
            pages = page.PageCount;
            number++;
        }
        while (number <= pages);
        return ids;
    }

    // Moves a request along the statuses, every step at the given time.
    public static async Task Move(FleetStore store, long userId, long id, Instant at, params RequestStatus[] path)
    {
        foreach (var to in path)
        {
            var changed = await store.ChangeStatus(
                id,
                new StatusChangeInput(
                    userId,
                    to,
                    to == RequestStatus.NeedsRepair ? "diagnosis" : null,
                    to == RequestStatus.Checking ? "work" : null,
                    null,
                    to == RequestStatus.Rejected ? "reason" : null),
                at);
            Assert.Equal(StoreStatus.Ok, changed.Status);
        }
    }

    public static Task Close(FleetStore store, long userId, long id, Instant at) =>
        Move(store, userId, id, at, RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair, RequestStatus.Checking, RequestStatus.Closed);
}
