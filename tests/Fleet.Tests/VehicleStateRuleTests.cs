using Fleet.Core;

namespace Fleet.Tests;

public class VehicleStateRuleTests
{
    public static TheoryData<RequestStatus[], VehicleState> Cases => new()
    {
        { [], VehicleState.Ok },
        { [RequestStatus.Closed], VehicleState.Ok },
        { [RequestStatus.Rejected], VehicleState.Ok },
        { [RequestStatus.Closed, RequestStatus.Rejected, RequestStatus.Closed], VehicleState.Ok },
        { [RequestStatus.New], VehicleState.Attention },
        { [RequestStatus.Accepted], VehicleState.Attention },
        { [RequestStatus.Diagnosing], VehicleState.Attention },
        { [RequestStatus.NeedsRepair], VehicleState.Attention },
        { [RequestStatus.Waiting], VehicleState.Attention },
        { [RequestStatus.Checking], VehicleState.Attention },
        { [RequestStatus.Closed, RequestStatus.New, RequestStatus.Rejected], VehicleState.Attention },
        { [RequestStatus.InRepair], VehicleState.InRepair },
        { [RequestStatus.InRepair, RequestStatus.New, RequestStatus.Waiting], VehicleState.InRepair },
        { [RequestStatus.New, RequestStatus.Waiting, RequestStatus.InRepair], VehicleState.InRepair },
        { [RequestStatus.Closed, RequestStatus.InRepair, RequestStatus.Rejected], VehicleState.InRepair },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void S5_1_The_state_follows_the_rule_for_every_case_of_the_table(RequestStatus[] statuses, VehicleState expected) =>
        Assert.Equal(expected, VehicleStateRule.Compute(statuses));

    [Fact]
    public void S5_1_Each_open_status_alone_needs_attention_except_in_repair()
    {
        foreach (var status in Enum.GetValues<RequestStatus>())
        {
            var expected = status == RequestStatus.InRepair
                ? VehicleState.InRepair
                : StatusRules.IsOpen(status) ? VehicleState.Attention : VehicleState.Ok;
            Assert.Equal(expected, VehicleStateRule.Compute(new[] { status }));
        }
    }
}
