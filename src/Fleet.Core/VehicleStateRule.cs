namespace Fleet.Core;

public static class VehicleStateRule
{
    // In repair when an open request is in repair, needs attention when any request is open, otherwise ok.
    public static VehicleState Compute(IEnumerable<RequestStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);
        var state = VehicleState.Ok;
        foreach (var status in statuses)
        {
            if (status == RequestStatus.InRepair)
            {
                return VehicleState.InRepair;
            }

            if (StatusRules.IsOpen(status))
            {
                state = VehicleState.Attention;
            }
        }

        return state;
    }
}
