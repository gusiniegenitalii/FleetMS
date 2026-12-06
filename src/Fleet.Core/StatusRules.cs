namespace Fleet.Core;

internal static class StatusRules
{
    // Transition table from tech.md, slice 4. Closed and rejected are final.
    internal static bool IsAllowed(RequestStatus from, RequestStatus to) => from switch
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
