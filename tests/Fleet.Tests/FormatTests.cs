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
    public void FormatInstant_uses_the_given_zone(string instant, string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        Assert.Equal(expected, Format.FormatInstant(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture), zone));
    }
}
