using System.Data.Common;
using System.Globalization;
using System.Text;
using Fleet.Core;
using Fleet.Data;
using Fleet.Sheets;

namespace Fleet.Presentation;

// Moves the rows of the answer sheet into the database and writes one ImportRun for every run.
public sealed class ImportService
{
    private const int MaxLogLength = 4000;

    private readonly ISheetSource _source;
    private readonly IFleetStore _store;
    private readonly AppState _state;
    private readonly IClock _clock;
    private int _running;

    public ImportService(ISheetSource source, IFleetStore store, AppState state, IClock clock)
    {
        _source = source;
        _store = store;
        _state = state;
        _clock = clock;
    }

    // Null when another run has not finished: runs never overlap.
    public async Task<ImportSummary?> Run(long? userId, Instant now, CancellationToken cancellation = default)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return null;
        }

        try
        {
            return await Execute(userId, now, cancellation);
        }
        catch (Exception e) when (IsStoreFailure(e))
        {
            // The database failed in the middle of a run: the run is reported, not thrown into the window or the timer.
            return await Fail(userId, now, e is FleetStoreException store ? store.Code : ErrorCode.DatabaseUnavailable);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    // The database layer wraps a driver error (a missing table, a dropped connection) in its own exception.
    internal static bool IsStoreFailure(Exception e) =>
        e is DbException or FleetStoreException or InvalidOperationException or TimeoutException || e.InnerException is DbException;

    // Writes the failed run when the database still answers; when it does not, the summary alone says what happened.
    private async Task<ImportSummary> Fail(long? userId, Instant now, ErrorCode code)
    {
        var summary = new ImportSummary(0, 0, 0, 0, code, Array.Empty<RowIssue>());
        try
        {
            return await Finish(userId, now, summary);
        }
        catch (Exception e) when (IsStoreFailure(e))
        {
            return summary;
        }
    }

    private async Task<ImportSummary> Execute(long? userId, Instant now, CancellationToken cancellation)
    {
        var sheet = _state.Settings!.Sheet;
        IReadOnlyList<IReadOnlyList<object?>> values;
        try
        {
            values = await _source.ReadAll(sheet, cancellation);
        }
        catch (SheetException e)
        {
            return await Finish(userId, now, new ImportSummary(0, 0, 0, 0, e.Code, Array.Empty<RowIssue>()));
        }

        var parsed = SheetParser.Parse(values, sheet.Headers);
        if (!parsed.IsOk)
        {
            return await Finish(userId, now, new ImportSummary(0, 0, 0, 0, parsed.Error, Array.Empty<RowIssue>()));
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(sheet.TimeZone);
        var lookup = new ImportLookup(await _store.ListVehicles(true), await _store.ListCategories(true));
        var requests = new List<ImportedRequest>();
        var issues = new List<RowIssue>();
        var failed = 0;
        foreach (var row in parsed.Value!)
        {
            var mapped = ImportRules.MapRow(row, lookup, zone);
            if (mapped.Request is { } request)
            {
                requests.Add(request);
                if (mapped.LinkDropped)
                {
                    issues.Add(new RowIssue(row.RowNumber, ErrorCode.LinkDropped));
                }
            }
            else
            {
                failed++;
                issues.Add(new RowIssue(row.RowNumber, mapped.Error!.Value));
            }
        }

        var inserted = await _store.InsertImported(requests, now);
        return await Finish(userId, now, new ImportSummary(parsed.Value!.Count, inserted.Inserted, inserted.Skipped, failed, null, issues));
    }

    private async Task<ImportSummary> Finish(long? userId, Instant startedAt, ImportSummary summary)
    {
        await _store.RecordImportRun(new ImportRunInput(
            startedAt,
            _clock.Now,
            userId,
            summary.RowsRead,
            summary.Imported,
            summary.Skipped,
            summary.Failed,
            summary.Error,
            BuildLog(summary.Issues)));
        return summary;
    }

    // One line "<row>:<code>" for each issue; when the text would pass the limit, the first lines that fit stay.
    private static string? BuildLog(IReadOnlyList<RowIssue> issues)
    {
        if (issues.Count == 0)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var issue in issues)
        {
            var line = issue.RowNumber.ToString(CultureInfo.InvariantCulture) + ":" + Mapper.ToDb(issue.Code);
            var added = line.Length + (builder.Length == 0 ? 0 : 1);
            if (builder.Length + added > MaxLogLength)
            {
                break;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(line);
        }

        return builder.ToString();
    }
}
