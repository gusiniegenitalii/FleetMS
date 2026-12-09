namespace Fleet.Core;

public static class StatusRules
{
    public static readonly IReadOnlyList<RequestStatus> OpenStatuses = new[]
    {
        RequestStatus.New,
        RequestStatus.Accepted,
        RequestStatus.Diagnosing,
        RequestStatus.NeedsRepair,
        RequestStatus.InRepair,
        RequestStatus.Waiting,
        RequestStatus.Checking,
    };

    // Open means not closed and not rejected.
    public static bool IsOpen(RequestStatus status) => status is not (RequestStatus.Closed or RequestStatus.Rejected);

    // Transition table from tech.md, slice 4. Closed and rejected are final.
    public static bool IsAllowed(RequestStatus from, RequestStatus to) => from switch
    {
        RequestStatus.New => to is RequestStatus.Accepted or RequestStatus.Rejected,
        RequestStatus.Accepted => to is RequestStatus.Diagnosing or RequestStatus.Rejected,
        RequestStatus.Diagnosing => to is RequestStatus.NeedsRepair or RequestStatus.Waiting or RequestStatus.Rejected,
        RequestStatus.NeedsRepair => to is RequestStatus.InRepair or RequestStatus.Waiting,
        RequestStatus.Waiting => to is RequestStatus.NeedsRepair or RequestStatus.InRepair,
        RequestStatus.InRepair => to is RequestStatus.Waiting or RequestStatus.Checking,
        RequestStatus.Checking => to is RequestStatus.Closed or RequestStatus.InRepair,
        _ => false,
    };
}
