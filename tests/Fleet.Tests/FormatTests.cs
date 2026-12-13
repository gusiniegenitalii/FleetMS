using Fleet.Core;

namespace Fleet.Tests;

public class FormatTests
{
    [Theory]
    [InlineData("2026-08-02T10:15:00Z", "Asia/Novokuznetsk", "02.08.2026 17:15")]
    [InlineData("2026-08-02T10:15:00Z", "UTC", "02.08.2026 10:15")]
    [InlineData("2026-01-15T10:00:00Z", "Europe/Berlin", "15.01.2026 11:00")]
    [InlineData("2026-03-29T00:59:00Z", "Europe/Berlin", "29.03.2026 01:59")]
    [InlineData("2026-03-29T01:00:00Z", "Europe/Berlin", "29.03.2026 03:00")]
    public void S0A_11_FormatInstant_uses_the_given_zone(string instant, string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        Assert.Equal(expected, Format.FormatInstant(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture), zone));
    }

    [Theory]
    [InlineData(0, "< 1 h")]
    [InlineData(30, "< 1 h")]
    [InlineData(59, "< 1 h")]
    [InlineData(-120, "< 1 h")]
    [InlineData(60, "1 h")]
    [InlineData(119, "1 h")]
    [InlineData(300, "5 h")]
    [InlineData(1380, "23 h")]
    [InlineData(1440, "1 d")]
    [InlineData(2880, "2 d")]
    [InlineData(1500, "1 d 1 h")]
    [InlineData(3300, "2 d 7 h")]
    public void S0A_11_FormatDuration_gives_whole_days_and_hours(int minutes, string expected) =>
        Assert.Equal(expected, Format.FormatDuration(TimeSpan.FromMinutes(minutes), "d", "h"));

    [Theory]
    [InlineData(23 * 60 + 59, "23 h")]
    [InlineData(24 * 60 - 1, "23 h")]
    [InlineData(47 * 60 + 59, "1 d 23 h")]
    [InlineData(48 * 60, "2 d")]
    [InlineData(10 * 24 * 60 + 61, "10 d 1 h")]
    public void S5_7_FormatDuration_rounds_down_at_the_edges_of_hours_and_days(int minutes, string expected) =>
        Assert.Equal(expected, Format.FormatDuration(TimeSpan.FromMinutes(minutes), "d", "h"));

    [Fact]
    public void S5_7_FormatDuration_gives_the_same_answer_for_a_span_across_the_summer_time_change()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var start = new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.FromHours(1));
        var end = TimeZoneInfo.ConvertTime(start.AddHours(24), zone);

        Assert.Equal("1 d", Format.FormatDuration(end - start, "d", "h"));
    }
}
