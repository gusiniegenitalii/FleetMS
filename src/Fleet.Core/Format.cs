using System.Globalization;

namespace Fleet.Core;

public static class Format
{
    public static string FormatInstant(Instant instant, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(instant, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }
}
