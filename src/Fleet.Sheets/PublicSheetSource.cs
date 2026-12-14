using System.Diagnostics.CodeAnalysis;
using System.Net;
using Fleet.Core;

namespace Fleet.Sheets;

// Reads the whole answer sheet by its link, with no key: the table must be open to everyone who has the link, as a reader.
[ExcludeFromCodeCoverage(Justification = "Calls the live Google endpoint; GvizTable, which reads the answer, is tested.")]
public sealed class PublicSheetSource : ISheetSource
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var address = new Uri(
            "https://docs.google.com/spreadsheets/d/" + Uri.EscapeDataString(sheet.SpreadsheetId)
            + "/gviz/tq?tqx=out:json&headers=1&sheet=" + Uri.EscapeDataString(sheet.TabName));
        try
        {
            using var response = await Client.GetAsync(address, cancellation);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                throw new SheetException(ErrorCode.SheetAccessDenied);
            }

            response.EnsureSuccessStatusCode();
            return GvizTable.Parse(await response.Content.ReadAsStringAsync(cancellation));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            if (cancellation.IsCancellationRequested)
            {
                throw;
            }

            throw new SheetException(ErrorCode.SheetUnavailable);
        }
    }
}
