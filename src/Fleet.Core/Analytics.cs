using System.Globalization;

namespace Fleet.Core;

public enum AnalyticsPeriod
{
    Days30,
    Days90,
    Days365,
}

public static class AnalyticsPeriods
{
    public static int Days(AnalyticsPeriod period) => period switch
    {
        AnalyticsPeriod.Days30 => 30,
        AnalyticsPeriod.Days90 => 90,
        AnalyticsPeriod.Days365 => 365,
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}

public sealed record FleetBlock(int Active, int Ok, int Attention, int InRepair);

public sealed record RequestsBlock(int Open, int New, int CreatedInPeriod);

public sealed record CategoryCount(string Name, int Count);

public sealed record VehicleCount(string FleetNumber, string PlateNumber, int Count);

public sealed record RepeatRow(string FleetNumber, string CategoryName, int Count);

public sealed record WeekCount(int IsoYear, int IsoWeek, int Count);

public sealed record AnalyticsReport(
    FleetBlock Fleet,
    RequestsBlock Requests,
    IReadOnlyList<CategoryCount> Categories,
    IReadOnlyList<VehicleCount> TopVehicles,
    IReadOnlyList<RepeatRow> Repeating,
    TimeSpan? AverageTimeToAccept,
    TimeSpan? AverageRepairDuration,
    IReadOnlyList<WeekCount> Weekly);

// Numbers for the analytics window. The period starts at `from` (included) and ends at `to` (excluded);
// weeks follow ISO 8601 in the given time zone; averages are null when no request qualifies.
public static class Analytics
{
    private const int TopVehicleCount = 10;

    public static AnalyticsReport Compute(AnalyticsInput input, Instant from, Instant to, Instant now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(zone);
        var vehicles = input.Vehicles.ToDictionary(v => v.Id);
        var categories = input.Categories.ToDictionary(c => c.Id);
        var inPeriod = input.Requests.Where(r => r.CreatedAt >= from && r.CreatedAt < to).ToList();
        var changes = input.Changes.ToLookup(c => c.RequestId);

        var statuses = input.Requests.ToLookup(r => r.VehicleId, r => r.Status);
        var states = input.Vehicles.Where(v => v.IsActive).Select(v => VehicleStateRule.Compute(statuses[v.Id])).ToList();
        var fleet = new FleetBlock(
            states.Count,
            states.Count(s => s == VehicleState.Ok),
            states.Count(s => s == VehicleState.Attention),
            states.Count(s => s == VehicleState.InRepair));
        var requests = new RequestsBlock(
            input.Requests.Count(r => StatusRules.IsOpen(r.Status)),
            input.Requests.Count(r => r.Status == RequestStatus.New),
            inPeriod.Count);

        var byCategory = inPeriod
            .GroupBy(r => r.CategoryId)
            .Select(g => new CategoryCount(categories[g.Key].Name, g.Count()))
            .OrderByDescending(c => c.Count)
            .ThenBy(c => Text.Fold(c.Name), StringComparer.Ordinal)
            .ToList();

        var top = inPeriod
            .GroupBy(r => r.VehicleId)
            .Select(g => new VehicleCount(vehicles[g.Key].FleetNumber, vehicles[g.Key].PlateNumber, g.Count()))
            .OrderByDescending(v => v.Count)
            .ThenBy(v => v.FleetNumber, Comparer<string>.Create(Text.NaturalCompare))
            .Take(TopVehicleCount)
            .ToList();

        var windowStart = RepeatRule.WindowStart(now);
        var repeating = input.Requests
            .Where(r => r.Status != RequestStatus.Rejected && r.CreatedAt >= windowStart)
            .GroupBy(r => (r.VehicleId, r.CategoryId))
            .Where(g => RepeatRule.IsRepeating(g.Count()))
            .Select(g => new RepeatRow(vehicles[g.Key.VehicleId].FleetNumber, categories[g.Key.CategoryId].Name, g.Count()))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => r.FleetNumber, Comparer<string>.Create(Text.NaturalCompare))
            .ThenBy(r => Text.Fold(r.CategoryName), StringComparer.Ordinal)
            .ToList();

        var accept = inPeriod
            .Select(r => FirstChange(changes[r.Id], RequestStatus.Accepted) is { } at ? (TimeSpan?)(at - r.CreatedAt) : null)
            .Where(span => span is not null)
            .Select(span => span!.Value)
            .ToList();
        var repair = inPeriod
            .Select(r => RepairSpan(changes[r.Id]))
            .Where(span => span is not null)
            .Select(span => span!.Value)
            .ToList();

        var weekly = inPeriod
            .Select(r => TimeZoneInfo.ConvertTime(r.CreatedAt, zone).DateTime)
            .GroupBy(local => (Year: ISOWeek.GetYear(local), Week: ISOWeek.GetWeekOfYear(local)))
            .OrderBy(g => g.Key.Year)
            .ThenBy(g => g.Key.Week)
            .Select(g => new WeekCount(g.Key.Year, g.Key.Week, g.Count()))
            .ToList();

        return new AnalyticsReport(fleet, requests, byCategory, top, repeating, Average(accept), Average(repair), weekly);
    }

    private static Instant? FirstChange(IEnumerable<StatusChange> changes, RequestStatus status)
    {
        Instant? first = null;
        foreach (var change in changes)
        {
            if (change.ToStatus == status && (first is null || change.At < first))
            {
                first = change.At;
            }
        }

        return first;
    }

    // From the first move to repair to the first check after it.
    private static TimeSpan? RepairSpan(IEnumerable<StatusChange> changes)
    {
        var list = changes.ToList();
        if (FirstChange(list, RequestStatus.InRepair) is not { } started)
        {
            return null;
        }

        var checks = list.Where(c => c.ToStatus == RequestStatus.Checking && c.At >= started).ToList();
        return checks.Count == 0 ? null : checks.Min(c => c.At) - started;
    }

    private static TimeSpan? Average(IReadOnlyList<TimeSpan> spans) =>
        spans.Count == 0 ? null : TimeSpan.FromTicks((long)spans.Average(s => s.Ticks));
}
