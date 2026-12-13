using System.Globalization;

namespace Fleet.Core;

public static class Format
{
    public static string FormatInstant(Instant instant, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(instant, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    // Whole days and hours, rounded down. Units come from the dictionary because Core holds no UI text.
    // A whole number for the screen and for files: digits only, the same on every machine.
    public static string FormatNumber(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string FormatDuration(TimeSpan duration, string dayUnit, string hourUnit)
    {
        ArgumentNullException.ThrowIfNull(dayUnit);
        ArgumentNullException.ThrowIfNull(hourUnit);
        var totalHours = duration <= TimeSpan.Zero ? 0 : (long)duration.TotalHours;
        if (totalHours == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"< 1 {hourUnit}");
        }

        var days = totalHours / 24;
        var hours = totalHours % 24;
        return (days, hours) switch
        {
            (0, _) => string.Create(CultureInfo.InvariantCulture, $"{hours} {hourUnit}"),
            (_, 0) => string.Create(CultureInfo.InvariantCulture, $"{days} {dayUnit}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{days} {dayUnit} {hours} {hourUnit}"),
        };
    }
}
