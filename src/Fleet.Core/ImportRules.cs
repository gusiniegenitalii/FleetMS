using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Fleet.Core;

// The result of mapping one table row: a request, or the reason it cannot be loaded.
// LinkDropped is true when the attachment link was refused and the request goes in without it.
public sealed record MappedRow(ImportedRequest? Request, ErrorCode? Error, bool LinkDropped);

// Vehicles by folded fleet number and categories by folded name, built once for a whole import run.
public sealed class ImportLookup
{
    private readonly Dictionary<string, Vehicle> _vehicles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Category> _categories = new(StringComparer.Ordinal);

    public ImportLookup(IEnumerable<Vehicle> vehicles, IEnumerable<Category> categories)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        ArgumentNullException.ThrowIfNull(categories);
        foreach (var vehicle in vehicles)
        {
            _vehicles.TryAdd(Text.Fold(vehicle.FleetNumber.Trim()), vehicle);
        }

        foreach (var category in categories)
        {
            _categories.TryAdd(Text.Fold(category.Name.Trim()), category);
        }
    }

    public Vehicle? FindVehicle(string? text) => Find(_vehicles, text);

    public Category? FindCategory(string? text) => Find(_categories, text);

    private static T? Find<T>(Dictionary<string, T> map, string? text)
        where T : class =>
        string.IsNullOrWhiteSpace(text) ? null : map.GetValueOrDefault(Text.Fold(text.Trim()));
}

public static class ImportRules
{
    public const int MaxDescriptionLength = 1000;

    // Google Sheets counts days from 1899-12-30; the limit keeps the date far inside the range of DateTime.
    private const double MaxSerial = 2_900_000;
    private static readonly DateTime SerialEpoch = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    // Turns a table row into a request. The first problem found is reported, in the order: time, vehicle,
    // category, urgency, description. A refused attachment link is not a problem: the request loads without it.
    public static MappedRow MapRow(SheetRow row, ImportLookup lookup, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(zone);
        if (ToUtc(row.TimestampSerial, zone) is not { } reportedAt)
        {
            return Fail(ErrorCode.TimestampInvalid);
        }

        var vehicle = lookup.FindVehicle(row.Vehicle);
        if (vehicle is null)
        {
            return Fail(ErrorCode.VehicleUnknown);
        }

        if (!vehicle.IsActive)
        {
            return Fail(ErrorCode.VehicleInactive);
        }

        var category = lookup.FindCategory(row.Category);
        if (category is null)
        {
            return Fail(ErrorCode.CategoryUnknown);
        }

        if (ParseUrgency(row.Urgency) is not { } urgency)
        {
            return Fail(ErrorCode.UrgencyUnknown);
        }

        var description = CleanDescription(row.Description);
        if (description.Length == 0)
        {
            return Fail(ErrorCode.DescriptionRequired);
        }

        var (link, dropped) = CleanLink(row.AttachmentUrl);
        var key = ImportKey(reportedAt, vehicle.FleetNumber, category.Name, description, urgency, link);
        var request = new ImportedRequest(key, row.RowNumber, vehicle.Id, category.Id, description, urgency, link, reportedAt);
        return new MappedRow(request, null, dropped);
    }

    // Hex SHA-256 of the fields that identify a form answer. The row number is not part of it, so rows that
    // move in the table do not load twice. The vehicle number and the category name are folded.
    public static string ImportKey(Instant reportedAt, string fleetNumber, string categoryName, string description, Urgency urgency, string? link)
    {
        ArgumentNullException.ThrowIfNull(fleetNumber);
        ArgumentNullException.ThrowIfNull(categoryName);
        ArgumentNullException.ThrowIfNull(description);
        var text = string.Join(
            '|',
            reportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            Text.Fold(fleetNumber),
            Text.Fold(categoryName),
            description,
            Text.Fold(SheetHeaders.UrgencyValues[(int)urgency]),
            link ?? string.Empty);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static MappedRow Fail(ErrorCode code) => new(null, code, false);

    // The serial is local time in the sheet's zone. A time that does not exist in the zone (the hour skipped
    // when the clocks go forward) is invalid; an hour that happens twice is read as standard time.
    private static Instant? ToUtc(double? serial, TimeZoneInfo zone)
    {
        if (serial is not { } value || !(value >= 0 && value < MaxSerial))
        {
            return null;
        }

        var days = Math.Floor(value);
        var seconds = Math.Round((value - days) * 86400, MidpointRounding.AwayFromZero);
        var local = SerialEpoch.AddTicks(((long)days * TimeSpan.TicksPerDay) + ((long)seconds * TimeSpan.TicksPerSecond));
        return zone.IsInvalidTime(local) ? null : new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }

    private static Urgency? ParseUrgency(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var key = Text.Fold(text.Trim());
        for (var i = 0; i < SheetHeaders.UrgencyValues.Count; i++)
        {
            if (string.Equals(Text.Fold(SheetHeaders.UrgencyValues[i]), key, StringComparison.Ordinal))
            {
                return (Urgency)i;
            }
        }

        return null;
    }

    // Line breaks become \n, the ends are trimmed, the text is cut to 1000 code points (never inside a surrogate pair).
    private static string CleanDescription(string? text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        if (normalized.Length <= MaxDescriptionLength)
        {
            return normalized;
        }

        var builder = new StringBuilder();
        var count = 0;
        foreach (var rune in normalized.EnumerateRunes())
        {
            if (count == MaxDescriptionLength)
            {
                break;
            }

            builder.Append(rune.ToString());
            count++;
        }

        return builder.ToString();
    }

    private static (string? Link, bool Dropped) CleanLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return (null, false);
        }

        return SafeLink.TryNormalize(url.Trim(), out var normalized) ? (normalized, false) : (null, true);
    }
}
