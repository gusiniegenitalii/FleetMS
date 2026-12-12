using Fleet.Core;

namespace Fleet.Sheets;

// Where the table rows come from.
public interface ISheetSource
{
    // Every cell of the sheet, the header row first. A cell is a number, a string or null (rows may be shorter than the header row).
    // Throws SheetException when the sheet cannot be read.
    Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation);
}

// The sheet could not be read; the code says why (sheet_unavailable or sheet_access_denied).
public sealed class SheetException : Exception
{
    public SheetException(ErrorCode code)
        : base(code.ToString())
    {
        Code = code;
    }

    public ErrorCode Code { get; }
}
