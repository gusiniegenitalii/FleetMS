using Fleet.Core;

namespace Fleet.Tests;

public class CoreRulesTests
{
    private static readonly HashSet<(RequestStatus, RequestStatus)> Allowed = new()
    {
        (RequestStatus.New, RequestStatus.Accepted),
        (RequestStatus.New, RequestStatus.Rejected),
        (RequestStatus.Accepted, RequestStatus.Diagnosing),
        (RequestStatus.Accepted, RequestStatus.Rejected),
        (RequestStatus.Diagnosing, RequestStatus.NeedsRepair),
        (RequestStatus.Diagnosing, RequestStatus.Waiting),
        (RequestStatus.Diagnosing, RequestStatus.Rejected),
        (RequestStatus.NeedsRepair, RequestStatus.InRepair),
        (RequestStatus.NeedsRepair, RequestStatus.Waiting),
        (RequestStatus.Waiting, RequestStatus.NeedsRepair),
        (RequestStatus.Waiting, RequestStatus.InRepair),
        (RequestStatus.InRepair, RequestStatus.Waiting),
        (RequestStatus.InRepair, RequestStatus.Checking),
        (RequestStatus.Checking, RequestStatus.Closed),
        (RequestStatus.Checking, RequestStatus.InRepair),
    };

    [Fact]
    public void Status_transitions_match_the_table_for_every_pair()
    {
        foreach (var from in Enum.GetValues<RequestStatus>())
        {
            foreach (var to in Enum.GetValues<RequestStatus>())
            {
                Assert.Equal(Allowed.Contains((from, to)), StatusRules.IsAllowed(from, to));
            }
        }

        Assert.False(StatusRules.IsAllowed((RequestStatus)99, RequestStatus.New));
    }

    [Fact]
    public void Open_means_neither_closed_nor_rejected()
    {
        Assert.Equal(7, StatusRules.OpenStatuses.Count);
        foreach (var status in Enum.GetValues<RequestStatus>())
        {
            var open = status is not (RequestStatus.Closed or RequestStatus.Rejected);
            Assert.Equal(open, StatusRules.IsOpen(status));
            Assert.Equal(open, StatusRules.OpenStatuses.Contains(status));
        }
    }

    [Fact]
    public void Vehicle_state_follows_the_open_requests()
    {
        Assert.Equal(VehicleState.Ok, VehicleStateRule.Compute(Array.Empty<RequestStatus>()));
        Assert.Equal(VehicleState.Ok, VehicleStateRule.Compute(new[] { RequestStatus.Closed, RequestStatus.Rejected }));
        Assert.Equal(VehicleState.Attention, VehicleStateRule.Compute(new[] { RequestStatus.Closed, RequestStatus.New }));
        Assert.Equal(VehicleState.Attention, VehicleStateRule.Compute(new[] { RequestStatus.Waiting, RequestStatus.Checking }));
        Assert.Equal(VehicleState.InRepair, VehicleStateRule.Compute(new[] { RequestStatus.New, RequestStatus.InRepair, RequestStatus.Closed }));
        Assert.Equal(VehicleState.InRepair, VehicleStateRule.Compute(new[] { RequestStatus.InRepair }));
        Assert.Throws<ArgumentNullException>(() => VehicleStateRule.Compute(null!));
    }

    [Fact]
    public void Repeat_rule_needs_three_requests_within_ninety_days()
    {
        Assert.False(RepeatRule.IsRepeating(2));
        Assert.True(RepeatRule.IsRepeating(3));
        Assert.True(RepeatRule.IsRepeating(10));
        Assert.Equal(3, RepeatRule.MinRequests);
        Assert.Equal(90, RepeatRule.WindowDays);
        var now = new Instant(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal(now.AddDays(-90), RepeatRule.WindowStart(now));
    }

    [Fact]
    public void Result_reports_success_only_without_an_error()
    {
        Assert.True(new Result<int>(1, null).IsOk);
        Assert.False(new Result<int>(0, ErrorCode.LoginFailed).IsOk);
    }

    [Fact]
    public void Every_record_can_be_built_and_compared()
    {
        var now = new Instant(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
        var user = new User(1, "boss", "Boss", Role.Admin, true, now);
        var vehicle = new Vehicle(2, "31", "A1", "Make", "Model", 100, new DateOnly(2026, 8, 1), true, now);
        var category = new Category(3, "Brakes", true);
        var request = new Request(4, 2, 3, "d", Urgency.Low, RequestStatus.New, null, null, null, null, null, null, "key", 2, now, now, now, null);
        var change = new StatusChange(5, 4, null, RequestStatus.New, null, now);
        var notification = new Notification(6, 1, 4, NotificationKind.Stale, now, null);
        var run = new ImportRun(7, now, now, null, 1, 1, 0, 0, null, null);
        var row = new RequestRow(4, "31", "A1", "Make", "Model", "Brakes", Urgency.Low, RequestStatus.New, now);
        var history = new HistoryRow(4, 2, "31", "A1", "Brakes", "d", RequestStatus.New, now, null);
        var details = new RequestDetails(request, vehicle, category, new[] { change }, null);
        var card = new VehicleCard(vehicle, VehicleState.Ok, new[] { row }, new[] { history }, new[] { new RepeatInfo(3, "Brakes", 3) });
        var analytics = new AnalyticsInput(new[] { vehicle }, new[] { request }, new[] { change }, new[] { category });
        var sheet = new SheetRow(2, 46000.5, "31", "Brakes", "d", "High", null);
        var imported = new ImportedRequest("key", 2, 2, 3, "d", Urgency.High, null, now);
        var summary = new ImportSummary(1, 1, 0, 0, null, new[] { new RowIssue(2, ErrorCode.VehicleUnknown) });
        var input = new ImportRunInput(now, now, null, 1, 1, 0, 0, null, null);
        var settings = new AppSettings(
            new DatabaseSettings("h", 5432, "n", "u", "p"),
            new SheetSettings("id", "tab", "key", "UTC", new SheetHeaderNames("a", "b", "c", "d", "e", "f")),
            "https://x/{fleetNumber}",
            0,
            4,
            "UTC");

        Assert.Equal(user, user with { });
        Assert.Equal(new UserCredentials(user, "hash"), new UserCredentials(user, "hash"));
        Assert.Equal(new NewUser("a", "b", Role.Mechanic), new NewUser("a", "b", Role.Mechanic));
        Assert.Equal(new LoginInput("a", "b"), new LoginInput("a", "b"));
        Assert.Equal(new StatusForm(RequestStatus.Closed, null, null, null, null), new StatusForm(RequestStatus.Closed, null, null, null, null));
        Assert.Equal(new StatusChangeInput(1, RequestStatus.Closed, null, null, null, null), new StatusChangeInput(1, RequestStatus.Closed, null, null, null, null));
        Assert.Equal(new VehicleInput("1", "A", "m", "m", null, null), new VehicleInput("1", "A", "m", "m", null, null));
        Assert.Equal(new InsertResult(1, 2), new InsertResult(1, 2));
        Assert.Equal(new SettingsIssue("f", ErrorCode.SettingsInvalid), new SettingsIssue("f", ErrorCode.SettingsInvalid));
        Assert.Equal(1, new Page<int>(new[] { 1 }, 1, 1, 1).Total);
        Assert.Equal(1, new RequestFilter(null, true, null, null, null, 1).PageNumber);
        Assert.Equal(30, new HistoryFilter(null, null, 30, true, 1).PeriodDays);
        Assert.NotNull(notification);
        Assert.NotNull(change);
        Assert.NotNull(run);
        Assert.NotNull(details);
        Assert.NotNull(card);
        Assert.NotNull(analytics);
        Assert.NotNull(sheet);
        Assert.NotNull(imported);
        Assert.NotNull(summary);
        Assert.NotNull(input);
        Assert.NotNull(settings);
    }
}
