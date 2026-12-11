using Fleet.Core;

namespace Fleet.Tests;

public class LoginThrottleTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static void Fail(LoginThrottle throttle, string login, int times, Instant at)
    {
        for (var i = 0; i < times; i++)
        {
            throttle.RecordFailure(login, at);
        }
    }

    [Fact]
    public void S1_4_Four_failures_do_not_block_and_the_fifth_does()
    {
        var throttle = new LoginThrottle();

        Fail(throttle, "boss", 4, Start);
        Assert.False(throttle.IsBlocked("boss", Start));

        throttle.RecordFailure("boss", Start);
        Assert.True(throttle.IsBlocked("boss", Start));
    }

    [Fact]
    public void S1_4_The_block_lasts_fifteen_minutes_and_then_the_login_is_clean()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 5, Start);

        Assert.True(throttle.IsBlocked("boss", Start.AddMinutes(14).AddSeconds(59)));
        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(15)));

        Fail(throttle, "boss", 4, Start.AddMinutes(16));
        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(16)));
    }

    [Fact]
    public void S1_4_Other_logins_are_not_affected()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 5, Start);

        Assert.True(throttle.IsBlocked("boss", Start));
        Assert.False(throttle.IsBlocked("mech", Start));
        Assert.False(throttle.IsBlocked("unknown", Start));
    }

    [Fact]
    public void S1_4_Failures_older_than_fifteen_minutes_do_not_count()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 4, Start);

        throttle.RecordFailure("boss", Start.AddMinutes(15));

        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(15)));
    }

    [Fact]
    public void S1_4_A_failure_just_inside_the_window_still_counts()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 4, Start);

        throttle.RecordFailure("boss", Start.AddMinutes(14).AddSeconds(59));

        Assert.True(throttle.IsBlocked("boss", Start.AddMinutes(14).AddSeconds(59)));
    }

    [Fact]
    public void S1_4_A_success_forgets_earlier_failures()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 4, Start);

        throttle.RecordSuccess("boss");
        Fail(throttle, "boss", 4, Start.AddMinutes(1));

        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(1)));
        throttle.RecordSuccess("nobody");
    }

    [Fact]
    public void S1_4_Failures_while_blocked_do_not_extend_the_block()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 5, Start);

        throttle.RecordFailure("boss", Start.AddMinutes(10));

        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(15)));
    }

    [Fact]
    public void S1_4_A_failure_after_the_block_expired_starts_a_new_count_without_a_prior_check()
    {
        var throttle = new LoginThrottle();
        Fail(throttle, "boss", 5, Start);

        Fail(throttle, "boss", 4, Start.AddMinutes(20));
        Assert.False(throttle.IsBlocked("boss", Start.AddMinutes(20)));

        throttle.RecordFailure("boss", Start.AddMinutes(20));
        Assert.True(throttle.IsBlocked("boss", Start.AddMinutes(20)));
    }

    [Fact]
    public void S1_4_Constants_match_the_rule()
    {
        Assert.Equal(5, LoginThrottle.MaxFailures);
        Assert.Equal(TimeSpan.FromMinutes(15), LoginThrottle.Window);
        Assert.Equal(TimeSpan.FromMinutes(15), LoginThrottle.BlockDuration);
    }
}
