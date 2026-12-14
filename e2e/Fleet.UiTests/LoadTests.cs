using System.Diagnostics;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Sheets;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

// The measurements of the operational slice. Every threshold is written in the test; the reference machine is 4 vCPU, 8 GB, PostgreSQL next to the application.
public class LoadTests
{
    private const int Vehicles = 500;
    private const int KnownRows = 20000;
    private const int NewRows = 1000;
    private const int SheetRows = 60;
    private static readonly TimeSpan FirstPageLimit = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan NewImportLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan KnownImportLimit = TimeSpan.FromSeconds(5);
    // 3 seconds is the limit on the reference machine; a shared CI runner is slower and noisier, so it gets twice as long.
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") is null ? 3 : 6);
    private static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(5);

    private sealed class RowsSource(IReadOnlyList<IReadOnlyList<object?>> rows) : ISheetSource
    {
        public Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation) => Task.FromResult(rows);
    }

    // The serial number a spreadsheet keeps for a moment, in the zone of the sheet.
    private static double Serial(DateTimeOffset moment, string zoneId) =>
        (TimeZoneInfo.ConvertTime(moment, TimeZoneInfo.FindSystemTimeZoneById(zoneId)).DateTime - new DateTime(1899, 12, 30)).TotalDays;

    private static List<IReadOnlyList<object?>> Rows(AppSettings settings, int from, int count, DateTimeOffset now)
    {
        var titles = settings.Sheet.Headers;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { titles.Timestamp, titles.Vehicle, titles.Category, titles.Description, titles.Urgency, titles.Attachment },
        };
        for (var i = from; i < from + count; i++)
        {
            rows.Add(new object?[]
            {
                Serial(now.AddMinutes(-i - 1), settings.Sheet.TimeZone),
                "V" + (i % Vehicles).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "Brakes",
                "row " + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "Средняя",
                null,
            });
        }

        return rows;
    }

    [Fact]
    public async Task SE_8_The_first_page_opens_in_300_ms_and_imports_keep_their_time_at_20000_requests_and_500_vehicles()
    {
        using var db = TestDatabase.Create();
        var settings = db.Settings();
        var now = DateTimeOffset.UtcNow;
        await using var store = await FleetStore.Open(db.ConnectionString());
        await store.CreateCategory("Brakes");
        for (var i = 0; i < Vehicles; i++)
        {
            await store.CreateVehicle(new VehicleInput("V" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "P" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "Make", "Model", null, null), now);
        }

        var state = new AppState { Settings = settings, Store = store };
        var known = Rows(settings, 0, KnownRows, now);
        var seeded = await new ImportService(new RowsSource(known), store, state, new SystemClock()).Run(null, now);
        Assert.Equal(KnownRows, seeded!.Imported);

        var filter = new RequestFilter(null, false, null, null, null, 1);
        await store.ListRequests(filter);
        var watch = Stopwatch.StartNew();
        var page = await store.ListRequests(filter);
        watch.Stop();
        Assert.Equal(KnownRows, page.Total);
        Assert.True(watch.Elapsed < FirstPageLimit, $"The first page took {watch.ElapsedMilliseconds} ms.");

        watch.Restart();
        var added = await new ImportService(new RowsSource(Rows(settings, KnownRows, NewRows, now)), store, state, new SystemClock()).Run(null, now);
        watch.Stop();
        Assert.Equal(NewRows, added!.Imported);
        Assert.True(watch.Elapsed < NewImportLimit, $"Importing {NewRows} new rows took {watch.ElapsedMilliseconds} ms.");

        watch.Restart();
        var again = await new ImportService(new RowsSource(known), store, state, new SystemClock()).Run(null, now);
        watch.Stop();
        Assert.Equal(0, again!.Imported);
        Assert.True(watch.Elapsed < KnownImportLimit, $"Importing {KnownRows} known rows took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public async Task SE_9_Five_clients_read_and_change_different_requests_at_once_and_one_request_is_changed_in_turn()
    {
        using var db = TestDatabase.Create();
        var settings = db.Settings();
        var now = DateTimeOffset.UtcNow;
        var stores = new List<FleetStore>();
        try
        {
            for (var i = 0; i < 5; i++)
            {
                stores.Add(await FleetStore.Open(db.ConnectionString()));
            }

            var first = stores[0];
            var mechanic = (await first.CreateUser(new NewUser("mech", "Mech", Role.Mechanic), "hash", now)).Value!;
            await first.CreateCategory("Brakes");
            for (var i = 0; i < SheetRows; i++)
            {
                await first.CreateVehicle(new VehicleInput("V" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "P" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "Make", "Model", null, null), now);
            }

            var state = new AppState { Settings = settings, Store = first };
            var sheet = Rows(settings, 0, SheetRows, now);
            await new ImportService(new RowsSource(sheet), first, state, new SystemClock()).Run(null, now);
            var all = (await first.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Total;
            Assert.Equal(SheetRows, all);
            var ids = new List<long>();
            for (var page = 1; ids.Count < all; page++)
            {
                var rows = (await first.ListRequests(new RequestFilter(null, false, null, null, null, page))).Items;
                ids.AddRange(rows.Select(r => r.Id));
            }

            var accept = new StatusChangeInput(mechanic.Id, RequestStatus.Accepted, null, null, null, null);
            var work = stores.Select((store, index) => Task.Run(async () =>
            {
                var done = 0;
                foreach (var id in ids.Skip(index * 10).Take(10))
                {
                    await store.ListRequests(new RequestFilter(null, false, null, null, null, 1));
                    var result = await store.ChangeStatus(id, accept, now);
                    done += result.Status == StoreStatus.Ok && result.Code is null ? 1 : 0;
                }

                return done;
            })).ToList();
            var results = await Task.WhenAll(work);

            Assert.All(results, done => Assert.Equal(10, done));
            var shared = ids[^1];
            var race = await Task.WhenAll(stores.Select(store => store.ChangeStatus(shared, accept, now)));
            // The client that comes second finds the request already accepted and gets the same result without an error (tech.md, slice 4, criterion 9);
            // the request is accepted once.
            Assert.All(race, r => Assert.True(r.Status == StoreStatus.Ok && r.Code is null));
            var details = await first.GetRequest(shared);
            Assert.Equal(1, details!.Changes.Count(c => c.ToStatus == RequestStatus.Accepted));
        }
        finally
        {
            foreach (var store in stores)
            {
                await store.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task SE_10_The_application_reaches_the_login_window_in_3_seconds_and_SE_11_leaves_in_5()
    {
        using var db = TestDatabase.Create();
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new NewUser("boss", "Boss", Role.Admin), Passwords.Hash("correct horse battery"), DateTimeOffset.UtcNow);
        }

        var watch = Stopwatch.StartNew();
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        host.WaitWindow("LoginWindow", StartLimit + TimeSpan.FromSeconds(10));
        watch.Stop();

        Assert.True(watch.Elapsed < StartLimit, $"The login window appeared after {watch.ElapsedMilliseconds} ms.");

        var exit = Stopwatch.StartNew();
        Assert.Equal(0, host.CloseAndWait(ExitLimit));
        exit.Stop();
        Assert.True(exit.Elapsed < ExitLimit);
    }
}
