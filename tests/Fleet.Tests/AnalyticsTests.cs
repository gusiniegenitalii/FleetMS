using Fleet.Core;

namespace Fleet.Tests;

public class AnalyticsTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static Vehicle Car(long id, string fleet, bool active = true) => new(id, fleet, "P" + id, "Make", "Model", null, null, active, Now);

    private static Category Cat(long id, string name) => new(id, name, true);

    private static Request Req(long id, long vehicle, long category, Instant created, RequestStatus status = RequestStatus.New) =>
        new(id, vehicle, category, "d", Urgency.Low, status, null, null, null, null, null, null, "k" + id, 2, created, created, created, null);

    private static StatusChange Chg(long id, long request, RequestStatus to, Instant at) => new(id, request, null, to, null, at);

    private static AnalyticsInput Input(IEnumerable<Vehicle> vehicles, IEnumerable<Category> categories, IEnumerable<Request> requests, IEnumerable<StatusChange>? changes = null) =>
        new(vehicles.ToList(), requests.ToList(), (changes ?? Array.Empty<StatusChange>()).ToList(), categories.ToList());

    private static AnalyticsReport Run(AnalyticsInput input, Instant? from = null, Instant? to = null, TimeZoneInfo? zone = null) =>
        Analytics.Compute(input, from ?? Now.AddDays(-30), to ?? Now, Now, zone ?? Utc);

    [Fact]
    public void S7_1_Empty_data_gives_zeros_empty_tables_and_no_averages()
    {
        var report = Run(Input(Array.Empty<Vehicle>(), Array.Empty<Category>(), Array.Empty<Request>()));

        Assert.Equal(new FleetBlock(0, 0, 0, 0), report.Fleet);
        Assert.Equal(new RequestsBlock(0, 0, 0), report.Requests);
        Assert.Empty(report.Categories);
        Assert.Empty(report.TopVehicles);
        Assert.Empty(report.Repeating);
        Assert.Empty(report.Weekly);
        Assert.Null(report.AverageTimeToAccept);
        Assert.Null(report.AverageRepairDuration);
    }

    [Fact]
    public void S7_1_One_request_is_counted_everywhere()
    {
        var report = Run(Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, new[] { Req(1, 1, 1, Now.AddDays(-1)) }));

        Assert.Equal(new FleetBlock(1, 0, 1, 0), report.Fleet);
        Assert.Equal(new RequestsBlock(1, 1, 1), report.Requests);
        Assert.Equal(new CategoryCount("Brakes", 1), Assert.Single(report.Categories));
        Assert.Equal(new VehicleCount("31", "P1", 1), Assert.Single(report.TopVehicles));
        Assert.Equal(1, Assert.Single(report.Weekly).Count);
        Assert.Empty(report.Repeating);
        Assert.Null(report.AverageTimeToAccept);
    }

    [Fact]
    public void S7_1_The_period_includes_its_start_and_excludes_its_end()
    {
        var from = Now.AddDays(-30);
        var requests = new[]
        {
            Req(1, 1, 1, from),
            Req(2, 1, 1, Now),
            Req(3, 1, 1, from.AddSeconds(-1)),
            Req(4, 1, 1, Now.AddSeconds(-1)),
        };

        var report = Run(Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, requests));

        Assert.Equal(2, report.Requests.CreatedInPeriod);
        Assert.Equal(2, Assert.Single(report.Categories).Count);
        Assert.Equal(2, Assert.Single(report.TopVehicles).Count);
        Assert.Equal(4, report.Requests.Open);
        Assert.Equal(4, report.Requests.New);
    }

    [Fact]
    public void S7_1_Averages_use_only_requests_of_the_period_that_reached_the_status()
    {
        var created = Now.AddDays(-10);
        var requests = new[]
        {
            Req(1, 1, 1, created),
            Req(2, 1, 1, created),
            Req(3, 1, 1, created),
            Req(4, 1, 1, Now.AddDays(-60)),
        };
        var changes = new[]
        {
            Chg(1, 1, RequestStatus.Accepted, created.AddHours(2)),
            Chg(2, 2, RequestStatus.Accepted, created.AddHours(6)),
            Chg(3, 2, RequestStatus.Accepted, created.AddHours(9)),
            Chg(4, 4, RequestStatus.Accepted, Now.AddDays(-59)),
            Chg(5, 1, RequestStatus.InRepair, created.AddHours(3)),
            Chg(6, 1, RequestStatus.InRepair, created.AddHours(5)),
            Chg(7, 1, RequestStatus.Checking, created.AddHours(15)),
            Chg(8, 1, RequestStatus.Checking, created.AddHours(20)),
            Chg(9, 2, RequestStatus.InRepair, created.AddHours(7)),
            Chg(10, 3, RequestStatus.Checking, created.AddHours(1)),
            Chg(11, 3, RequestStatus.InRepair, created.AddHours(8)),
            Chg(12, 4, RequestStatus.InRepair, Now.AddDays(-58)),
            Chg(13, 4, RequestStatus.Checking, Now.AddDays(-57)),
        };

        var report = Run(Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, requests, changes));

        Assert.Equal(TimeSpan.FromHours(4), report.AverageTimeToAccept);
        Assert.Equal(TimeSpan.FromHours(12), report.AverageRepairDuration);
    }

    [Fact]
    public void S7_1_Averages_do_not_depend_on_the_order_of_the_journal()
    {
        var created = Now.AddDays(-5);
        var changes = new[]
        {
            Chg(1, 1, RequestStatus.Accepted, created.AddHours(5)),
            Chg(2, 1, RequestStatus.Accepted, created.AddHours(2)),
            Chg(3, 1, RequestStatus.Checking, created.AddHours(10)),
            Chg(4, 1, RequestStatus.InRepair, created.AddHours(4)),
        };

        var report = Run(Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, new[] { Req(1, 1, 1, created) }, changes));

        Assert.Equal(TimeSpan.FromHours(2), report.AverageTimeToAccept);
        Assert.Equal(TimeSpan.FromHours(6), report.AverageRepairDuration);
    }

    [Fact]
    public void S7_1_Weeks_follow_iso_8601_in_the_given_zone()
    {
        var from = new Instant(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new Instant(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var requests = new[]
        {
            Req(1, 1, 1, new Instant(2026, 8, 2, 18, 0, 0, TimeSpan.Zero)),
            Req(2, 1, 1, new Instant(2026, 8, 3, 10, 0, 0, TimeSpan.Zero)),
        };
        var input = Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, requests);

        var utc = Analytics.Compute(input, from, to, Now, Utc);
        var local = Analytics.Compute(input, from, to, Now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Novokuznetsk"));

        Assert.Equal(new[] { new WeekCount(2026, 31, 1), new WeekCount(2026, 32, 1) }, utc.Weekly);
        Assert.Equal(new[] { new WeekCount(2026, 32, 2) }, local.Weekly);
    }

    [Fact]
    public void S7_1_The_iso_year_can_differ_from_the_calendar_year_and_weeks_come_in_order()
    {
        var from = new Instant(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new Instant(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var requests = new[]
        {
            Req(1, 1, 1, new Instant(2027, 1, 4, 10, 0, 0, TimeSpan.Zero)),
            Req(2, 1, 1, new Instant(2027, 1, 1, 10, 0, 0, TimeSpan.Zero)),
            Req(3, 1, 1, new Instant(2026, 12, 28, 10, 0, 0, TimeSpan.Zero)),
            Req(4, 1, 1, new Instant(2026, 12, 29, 10, 0, 0, TimeSpan.Zero)),
        };

        var report = Analytics.Compute(Input(new[] { Car(1, "31") }, new[] { Cat(1, "Brakes") }, requests), from, to, Now, Utc);

        Assert.Equal(new[] { new WeekCount(2026, 53, 3), new WeekCount(2027, 1, 1) }, report.Weekly);
    }

    [Fact]
    public void S7_1_The_ten_busiest_vehicles_are_listed_and_ties_sort_by_natural_fleet_number()
    {
        var vehicles = Enumerable.Range(1, 12).Select(i => Car(i, (i + 8).ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        var requests = new List<Request> { Req(100, 12, 1, Now.AddDays(-1)), Req(101, 12, 1, Now.AddDays(-2)) };
        for (var i = 1; i <= 11; i++)
        {
            requests.Add(Req(i, i, 1, Now.AddDays(-3)));
        }

        var report = Run(Input(vehicles, new[] { Cat(1, "Brakes") }, requests));

        Assert.Equal(10, report.TopVehicles.Count);
        Assert.Equal("20", report.TopVehicles[0].FleetNumber);
        Assert.Equal(3, report.TopVehicles[0].Count);
        Assert.Equal(new[] { "9", "10", "11", "12", "13", "14", "15", "16", "17" }, report.TopVehicles.Skip(1).Select(v => v.FleetNumber));
    }

    [Fact]
    public void S7_1_Repeating_faults_follow_the_repeat_rule_on_the_current_moment()
    {
        var start = Now.AddDays(-90);
        var requests = new[]
        {
            Req(1, 1, 1, start),
            Req(2, 1, 1, Now.AddDays(-5)),
            Req(3, 1, 1, Now.AddDays(-1)),
            Req(4, 2, 1, start.AddSeconds(-1)),
            Req(5, 2, 1, Now.AddDays(-5)),
            Req(6, 2, 1, Now.AddDays(-1)),
            Req(7, 3, 1, Now.AddDays(-5), RequestStatus.Rejected),
            Req(8, 3, 1, Now.AddDays(-4)),
            Req(9, 3, 1, Now.AddDays(-3)),
            Req(10, 1, 2, Now.AddDays(-5)),
            Req(11, 1, 2, Now.AddDays(-4)),
            Req(12, 1, 2, Now.AddDays(-3)),
            Req(13, 1, 2, Now.AddDays(-2)),
        };
        var input = Input(
            new[] { Car(1, "31"), Car(2, "9"), Car(3, "10") },
            new[] { Cat(1, "Brakes"), Cat(2, "Engine") },
            requests);

        var report = Analytics.Compute(input, Now.AddDays(-1), Now, Now, Utc);

        Assert.Equal(new[] { new RepeatRow("31", "Engine", 4), new RepeatRow("31", "Brakes", 3) }, report.Repeating);
    }

    [Fact]
    public void S7_1_Repeating_rows_with_equal_counts_sort_by_fleet_number_and_category()
    {
        var requests = new List<Request>();
        long id = 0;
        foreach (var (vehicle, category) in new[] { (1L, 1L), (2L, 1L), (2L, 2L) })
        {
            for (var i = 0; i < 3; i++)
            {
                requests.Add(Req(++id, vehicle, category, Now.AddDays(-1)));
            }
        }

        var report = Run(Input(new[] { Car(1, "10"), Car(2, "9") }, new[] { Cat(1, "b"), Cat(2, "A") }, requests));

        Assert.Equal(
            new[] { new RepeatRow("9", "A", 3), new RepeatRow("9", "b", 3), new RepeatRow("10", "b", 3) },
            report.Repeating);
    }

    [Fact]
    public void S7_1_The_fleet_block_counts_only_active_vehicles_by_state()
    {
        var vehicles = new[] { Car(1, "1"), Car(2, "2"), Car(3, "3"), Car(4, "4", active: false), Car(5, "5") };
        var requests = new[]
        {
            Req(1, 1, 1, Now.AddDays(-1), RequestStatus.InRepair),
            Req(2, 2, 1, Now.AddDays(-1), RequestStatus.Accepted),
            Req(3, 3, 1, Now.AddDays(-1), RequestStatus.Closed),
            Req(4, 4, 1, Now.AddDays(-1), RequestStatus.New),
        };

        var report = Run(Input(vehicles, new[] { Cat(1, "Brakes") }, requests));

        Assert.Equal(new FleetBlock(4, 2, 1, 1), report.Fleet);
        Assert.Equal(new RequestsBlock(3, 1, 4), report.Requests);
    }

    [Fact]
    public void S7_1_Categories_sort_by_count_and_then_by_folded_name()
    {
        var requests = new[]
        {
            Req(1, 1, 1, Now.AddDays(-1)),
            Req(2, 1, 2, Now.AddDays(-1)),
            Req(3, 1, 3, Now.AddDays(-1)),
            Req(4, 1, 3, Now.AddDays(-1)),
        };

        var report = Run(Input(new[] { Car(1, "31") }, new[] { Cat(1, "b"), Cat(2, "A"), Cat(3, "z") }, requests));

        Assert.Equal(new[] { "z", "A", "b" }, report.Categories.Select(c => c.Name));
    }

    [Fact]
    public void S7_1_Arguments_are_checked_and_periods_have_their_days()
    {
        var input = Input(Array.Empty<Vehicle>(), Array.Empty<Category>(), Array.Empty<Request>());
        Assert.Throws<ArgumentNullException>(() => Analytics.Compute(null!, Now, Now, Now, Utc));
        Assert.Throws<ArgumentNullException>(() => Analytics.Compute(input, Now, Now, Now, null!));
        Assert.Equal(30, AnalyticsPeriods.Days(AnalyticsPeriod.Days30));
        Assert.Equal(90, AnalyticsPeriods.Days(AnalyticsPeriod.Days90));
        Assert.Equal(365, AnalyticsPeriods.Days(AnalyticsPeriod.Days365));
        Assert.Throws<ArgumentOutOfRangeException>(() => AnalyticsPeriods.Days((AnalyticsPeriod)9));
    }
}
