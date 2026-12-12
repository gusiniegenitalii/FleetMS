using System.Diagnostics.CodeAnalysis;
using System.Net;
using Fleet.Core;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Services;
using Google.Apis.Sheets.v4;

namespace Fleet.Sheets;

// Reads the whole answer sheet through the Google Sheets API as the service account, read only.
// The key file is read for the request and not kept.
[ExcludeFromCodeCoverage(Justification = "Calls the live Google Sheets API; tests use FakeSheetSource and the UI tests use the test source.")]
public sealed class GoogleSheetSource : ISheetSource
{
    public async Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        try
        {
#pragma warning disable CS0618 // the key file is the only credential this application takes
            var credential = GoogleCredential.FromFile(sheet.ServiceAccountKeyPath).CreateScoped(SheetsService.Scope.SpreadsheetsReadonly);
#pragma warning restore CS0618
            using var service = new SheetsService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = "FleetMS",
            });
            var request = service.Spreadsheets.Values.Get(sheet.SpreadsheetId, "'" + sheet.TabName.Replace("'", "''", StringComparison.Ordinal) + "'");
            request.ValueRenderOption = SpreadsheetsResource.ValuesResource.GetRequest.ValueRenderOptionEnum.UNFORMATTEDVALUE;
            request.DateTimeRenderOption = SpreadsheetsResource.ValuesResource.GetRequest.DateTimeRenderOptionEnum.SERIALNUMBER;
            var response = await request.ExecuteAsync(cancellation);
            return response.Values is null
                ? Array.Empty<IReadOnlyList<object?>>()
                : response.Values.Select(row => (IReadOnlyList<object?>)row.Cast<object?>().ToList()).ToList();
        }
        catch (GoogleApiException e) when (e.HttpStatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            throw new SheetException(ErrorCode.SheetAccessDenied);
        }
        catch (Exception e) when (e is TokenResponseException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            // The key file is missing, unreadable or refused by Google.
            throw new SheetException(ErrorCode.SheetAccessDenied);
        }
        catch (Exception e) when (e is GoogleApiException or HttpRequestException or TaskCanceledException)
        {
            // No network, a wrong spreadsheet id or a missing tab. A cancelled run is not a failure of the source.
            if (cancellation.IsCancellationRequested)
            {
                throw;
            }

            throw new SheetException(ErrorCode.SheetUnavailable);
        }
    }
}
