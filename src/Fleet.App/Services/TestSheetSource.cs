using System.Text.Json;
using Fleet.Core;
using Fleet.Sheets;

namespace Fleet.App.Services;

// Replaces Google in UI tests: FLEET_TEST_SHEET names a JSON file {"delayMs": 0, "rows": [[...], ...]}.
// Never used when the variable is not set, so the real table is the only source in normal runs.
public sealed class TestSheetSource : ISheetSource
{
    public const string EnvironmentVariable = "FLEET_TEST_SHEET";

    private readonly string _path;

    public TestSheetSource(string path)
    {
        _path = path;
    }

    public async Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(_path, cancellation));
        var root = document.RootElement;
        if (root.TryGetProperty("delayMs", out var delay))
        {
            await Task.Delay(delay.GetInt32(), cancellation);
        }

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var row in root.GetProperty("rows").EnumerateArray())
        {
            rows.Add(row.EnumerateArray().Select(Cell).ToList());
        }

        return rows;
    }

    private static object? Cell(JsonElement cell) => cell.ValueKind switch
    {
        JsonValueKind.Number => cell.GetDouble(),
        JsonValueKind.String => cell.GetString(),
        _ => null,
    };
}
