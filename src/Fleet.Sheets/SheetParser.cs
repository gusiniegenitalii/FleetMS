using System.Globalization;
using Fleet.Core;

namespace Fleet.Sheets;

// Turns the cells of the sheet into rows. The first row holds the column titles.
public static class SheetParser
{
    // Columns are found by their folded titles, in any order; other columns are ignored. A missing required title
    // is sheet_headers_invalid. Row numbers are the numbers in the sheet (the title row is 1). Empty rows are skipped.
    public static Result<IReadOnlyList<SheetRow>> Parse(IReadOnlyList<IReadOnlyList<object?>> values, SheetHeaderNames headers)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(headers);
        if (values.Count == 0)
        {
            return new Result<IReadOnlyList<SheetRow>>(null, ErrorCode.SheetHeadersInvalid);
        }

        var titles = values[0].Select(cell => Folded(AsText(cell))).ToList();
        var timestamp = titles.IndexOf(Folded(headers.Timestamp));
        var vehicle = titles.IndexOf(Folded(headers.Vehicle));
        var category = titles.IndexOf(Folded(headers.Category));
        var description = titles.IndexOf(Folded(headers.Description));
        var urgency = titles.IndexOf(Folded(headers.Urgency));
        var attachment = titles.IndexOf(Folded(headers.Attachment));
        if (new[] { timestamp, vehicle, category, description, urgency }.Any(index => index < 0))
        {
            return new Result<IReadOnlyList<SheetRow>>(null, ErrorCode.SheetHeadersInvalid);
        }

        var rows = new List<SheetRow>();
        for (var i = 1; i < values.Count; i++)
        {
            var cells = values[i];
            if (cells.All(cell => string.IsNullOrWhiteSpace(AsText(cell))))
            {
                continue;
            }

            rows.Add(new SheetRow(
                i + 1,
                AsNumber(Cell(cells, timestamp)),
                AsText(Cell(cells, vehicle)),
                AsText(Cell(cells, category)),
                AsText(Cell(cells, description)),
                AsText(Cell(cells, urgency)),
                attachment < 0 ? null : AsText(Cell(cells, attachment))));
        }

        return new Result<IReadOnlyList<SheetRow>>(rows, null);
    }

    private static string Folded(string? text) => Text.Fold((text ?? string.Empty).Trim());

    // The API leaves out the empty cells at the end of a row.
    private static object? Cell(IReadOnlyList<object?> cells, int index) => index < cells.Count ? cells[index] : null;

    private static double? AsNumber(object? cell) => cell switch
    {
        double or float or decimal or long or int or short or byte => Convert.ToDouble(cell, CultureInfo.InvariantCulture),
        _ => null,
    };

    // A number becomes its text without the fraction: 31 and 31.0 are both "31".
    private static string? AsText(object? cell) => cell switch
    {
        null => null,
        string text => text,
        double or float or decimal => Math.Truncate(Convert.ToDouble(cell, CultureInfo.InvariantCulture)).ToString("0", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => cell.ToString(),
    };
}
