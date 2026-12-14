using Fleet.Core;

namespace Fleet.Sheets;

// A key file in the settings means the table is read as the service account; without one it is read by its link.
public sealed class ChoosingSheetSource(ISheetSource withKey, ISheetSource byLink) : ISheetSource
{
    public Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return string.IsNullOrWhiteSpace(sheet.ServiceAccountKeyPath)
            ? byLink.ReadAll(sheet, cancellation)
            : withKey.ReadAll(sheet, cancellation);
    }
}
