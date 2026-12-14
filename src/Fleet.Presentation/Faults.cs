using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;
using Serilog;

namespace Fleet.Presentation;

public enum FaultAction
{
    Continue,
    Shutdown,
}

// The window that tells the user about a fault. The database dialog offers "Repeat": it calls `retry` and closes when that says the database answers again.
public interface IFaultDialog
{
    Task ShowDatabaseUnavailable(string text, Func<Task<bool>> retry);

    void ShowUnexpected(string text);
}

// Decides what an exception that nobody handled means for the application and tells the user without a stack or a path.
public sealed class FaultHandler
{
    private readonly ILogger _log;
    private readonly IFaultDialog _dialog;

    public FaultHandler(ILogger log, IFaultDialog dialog)
    {
        _log = log;
        _dialog = dialog;
    }

    // The code of a database fault found anywhere along the chain of inner exceptions.
    public static bool IsDatabaseUnavailable(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is FleetStoreException { Code: ErrorCode.DatabaseUnavailable })
            {
                return true;
            }
        }

        return false;
    }

    // A fault of a background task never closes the application; a fault of the window does, after the user has been told.
    public async Task<FaultAction> Handle(Exception exception, bool background, Func<Task<bool>> ping)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(ping);
        if (IsDatabaseUnavailable(exception))
        {
            _log.Warning("db.unavailable {ExceptionType}", exception.GetType().Name);
            if (!background)
            {
                await _dialog.ShowDatabaseUnavailable(Translator.T(Locale.Ru, MessageKey.Error_DatabaseUnavailable), ping);
            }

            return FaultAction.Continue;
        }

        // Only the type is written: a message may carry user data or connection details.
        _log.Error("app.unhandled {ExceptionType} {Background}", exception.GetType().Name, background);
        if (background)
        {
            return FaultAction.Continue;
        }

        _dialog.ShowUnexpected(Translator.T(Locale.Ru, MessageKey.Fault_Unexpected));
        return FaultAction.Shutdown;
    }
}

// Closes what the application holds when it exits: the timers first, then the store.
public static class AppShutdown
{
    public static async Task Run(IEnumerable<IDisposable> jobs, IAsyncDisposable? store)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        foreach (var job in jobs)
        {
            job.Dispose();
        }

        if (store is not null)
        {
            await store.DisposeAsync();
        }
    }
}
