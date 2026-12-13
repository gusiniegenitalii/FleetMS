using System.Buffers;
using System.Text;

namespace Fleet.Core;

// CSV for spreadsheets: ';' as the separator, CRLF between rows, UTF-8 with a byte order mark.
// A cell that a spreadsheet could read as a formula gets a leading apostrophe.
public static class CsvWriter
{
    private static readonly char[] FormulaStarts = { '=', '+', '-', '@', '\t', '\r' };
    private static readonly SearchValues<char> NeedsQuotes = SearchValues.Create("\";\r\n");

    public static byte[] Write(IEnumerable<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            text.Append(string.Join(';', row.Select(Cell))).Append("\r\n");
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(text.ToString()))
            .ToArray();
    }

    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = Array.IndexOf(FormulaStarts, value[0]) >= 0 ? "'" + value : value;
        return safe.AsSpan().IndexOfAny(NeedsQuotes) >= 0
            ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : safe;
    }
}
