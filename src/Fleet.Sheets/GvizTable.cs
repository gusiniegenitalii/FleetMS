using System.Globalization;
using System.Text.Json;
using Fleet.Core;

namespace Fleet.Sheets;

// Reads the answer of the public table endpoint of Google Sheets (the "gviz" JSON). The header row comes from the column labels,
// every other row from the table rows; dates become serial numbers as the Sheets API gives them with the serial number option.
public static class GvizTable
{
    private const string Marker = "setResponse(";
    private static readonly DateTime SerialEpoch = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    public static IReadOnlyList<IReadOnlyList<object?>> Parse(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var start = body.IndexOf(Marker, StringComparison.Ordinal);
        var end = body.LastIndexOf(')');
        if (start < 0 || end <= start)
        {
            // A table that is not open to the link answers with the sign-in page, not with data.
            throw new SheetException(ErrorCode.SheetAccessDenied);
        }

        try
        {
            using var document = JsonDocument.Parse(body[(start + Marker.Length)..end]);
            return ReadTable(document.RootElement);
        }
        catch (JsonException)
        {
            throw new SheetException(ErrorCode.SheetUnavailable);
        }
    }

    private static List<IReadOnlyList<object?>> ReadTable(JsonElement root)
    {
        if (!root.TryGetProperty("status", out var status) || status.GetString() != "ok" || !root.TryGetProperty("table", out var table))
        {
            throw new SheetException(IsAccessError(root) ? ErrorCode.SheetAccessDenied : ErrorCode.SheetUnavailable);
        }

        var columns = table.GetProperty("cols").EnumerateArray().ToList();
        var types = columns.Select(c => c.TryGetProperty("type", out var type) ? type.GetString() : null).ToList();
        var result = new List<IReadOnlyList<object?>>
        {
            columns.Select(c => (object?)(c.TryGetProperty("label", out var label) ? label.GetString() : null)).ToList(),
        };
        foreach (var row in table.GetProperty("rows").EnumerateArray())
        {
            var cells = row.GetProperty("c").EnumerateArray().ToList();
            result.Add(types.Select((type, index) => index < cells.Count ? ToCell(cells[index], type) : null).ToList());
        }

        return result;
    }

    private static bool IsAccessError(JsonElement root) =>
        root.TryGetProperty("errors", out var errors)
        && errors.EnumerateArray().Any(e => e.TryGetProperty("reason", out var reason) && reason.GetString() == "access_denied");

    private static object? ToCell(JsonElement cell, string? type)
    {
        if (cell.ValueKind != JsonValueKind.Object || !cell.TryGetProperty("v", out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.True => "TRUE",
            JsonValueKind.False => "FALSE",
            JsonValueKind.Array => TimeOfDay(value),
            JsonValueKind.String => type is "date" or "datetime" ? DateSerial(value.GetString()!) : value.GetString(),
            _ => null,
        };
    }

    // "Date(2026,11,14,10,30,0)": the month counts from zero.
    private static object DateSerial(string text)
    {
        if (!text.StartsWith("Date(", StringComparison.Ordinal) || !text.EndsWith(')'))
        {
            return text;
        }

        var parts = text[5..^1].Split(',');
        var numbers = new int[6];
        for (var i = 0; i < parts.Length && i < numbers.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return text;
            }
        }

        return (new DateTime(numbers[0], numbers[1] + 1, numbers[2], numbers[3], numbers[4], numbers[5], DateTimeKind.Unspecified) - SerialEpoch).TotalDays;
    }

    // [hours, minutes, seconds] as a part of a day.
    private static object? TimeOfDay(JsonElement parts)
    {
        var numbers = parts.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Number).Select(p => p.GetDouble()).ToList();
        return numbers.Count >= 3 ? (numbers[0] * 3600 + numbers[1] * 60 + numbers[2]) / 86400 : null;
    }
}
