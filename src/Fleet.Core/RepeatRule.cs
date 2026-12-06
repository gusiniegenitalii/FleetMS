namespace Fleet.Core;

// A repeating fault is a vehicle and category pair with three or more requests (rejected ones excluded)
// created no earlier than 90 days before now. The boundary is included.
public static class RepeatRule
{
    public const int MinRequests = 3;
    public const int WindowDays = 90;

    public static Instant WindowStart(Instant now) => now.AddDays(-WindowDays);

    public static bool IsRepeating(int requestCount) => requestCount >= MinRequests;
}
