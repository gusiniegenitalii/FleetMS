using Fleet.Core;
using Serilog;

namespace Fleet.Presentation;

public interface IClock
{
    Instant Now { get; }
}

public sealed class SystemClock : IClock
{
    public Instant Now => DateTimeOffset.UtcNow;
}

public enum WindowKind
{
    FirstRun,
    Login,
    Settings,
    Main,
    VehicleEdit,
    VehicleQr,
    UserEdit,
    About,
}

public interface INavigator
{
    void Show(WindowKind window);

    void CloseAllExcept(WindowKind window);
}

public interface IDialogs
{
    Task<bool> Confirm(string title, string message, string confirmText);
}

public enum FileSaveResult
{
    Saved,
    Cancelled,
    Failed,
}

public interface IFileSaver
{
    Task<FileSaveResult> Save(string suggestedName, string filter, byte[] content);
}

// Opens a link in the default browser. The caller passes the link through SafeLink first.
public interface ILauncher
{
    void Open(string url);
}

public enum SettingsLoadStatus
{
    Ok,
    Missing,
    Corrupt,
}

public sealed record SettingsLoad(SettingsLoadStatus Status, AppSettings? Settings);

public interface ISettingsStore
{
    // A corrupt file is renamed with the suffix .bad and reported as Corrupt; it is never overwritten silently.
    SettingsLoad Load();

    // The store protects the password itself; Database.PasswordProtected of the argument is ignored.
    void Save(AppSettings settings, string databasePassword);
}

public interface ISecretProtector
{
    string Protect(string plain);

    string Unprotect(string protectedBase64);
}

// Security-relevant events. Only the event name and the user id are written: never a password or a typed login.
public interface IAuditLog
{
    void Record(string eventName, long? userId);
}

public sealed class SerilogAuditLog(ILogger logger) : IAuditLog
{
    public void Record(string eventName, long? userId) =>
        logger.Information("audit {AuditEvent} {UserId}", eventName, userId);
}
