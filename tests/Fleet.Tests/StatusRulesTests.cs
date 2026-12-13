using Fleet.Core;

namespace Fleet.Tests;

public class StatusRulesTests
{
    // The table of tech.md, slice 4, written out pair by pair.
    private static readonly (RequestStatus From, RequestStatus To)[] Allowed =
    [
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
    ];

    [Fact]
    public void S4_5_Every_one_of_the_81_pairs_is_allowed_only_when_the_table_lists_it()
    {
        var statuses = Enum.GetValues<RequestStatus>();
        Assert.Equal(9, statuses.Length);

        foreach (var from in statuses)
        {
            foreach (var to in statuses)
            {
                Assert.Equal(Allowed.Contains((from, to)), StatusRules.IsAllowed(from, to));
            }
        }

        Assert.Equal(15, Allowed.Length);
    }

    [Theory]
    [InlineData(RequestStatus.Closed)]
    [InlineData(RequestStatus.Rejected)]
    public void S4_5_A_closed_or_rejected_request_cannot_move_anywhere(RequestStatus final)
    {
        Assert.All(Enum.GetValues<RequestStatus>(), to => Assert.False(StatusRules.IsAllowed(final, to)));
    }
}
