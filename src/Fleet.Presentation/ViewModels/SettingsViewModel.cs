using System.Globalization;
using System.Security.Cryptography;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// The settings window. Every invalid field is reported at once; nothing is written while any field is invalid.
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly ISettingsStore _store;
    private readonly ISecretProtector _protector;
    private readonly IAuditLog _audit;
    private readonly Func<string, Task<IFleetStore>> _openStore;
    private bool _isBusy;
    private string _statusText = string.Empty;
    private bool _statusIsError;
    private IReadOnlyDictionary<string, string> _errors = new Dictionary<string, string>();
    private string _host;
    private string _port;
    private string _databaseName;
    private string _user;
    private string _spreadsheetId;
    private string _tabName;
    private string _keyPath;
    private string _sheetTimeZone;
    private string _headerTimestamp;
    private string _headerVehicle;
    private string _headerCategory;
    private string _headerDescription;
    private string _headerUrgency;
    private string _headerAttachment;
    private string _formUrlTemplate;
    private string _autoMinutes;
    private string _staleHours;
    private string _displayTimeZone;

    public SettingsViewModel(
        Session session,
        AppState state,
        ISettingsStore store,
        ISecretProtector protector,
        IAuditLog audit,
        Func<string, Task<IFleetStore>> openStore)
    {
        _session = session;
        _state = state;
        _store = store;
        _protector = protector;
        _audit = audit;
        _openStore = openStore;
        var current = state.Settings;
        var headers = current?.Sheet.Headers ?? SheetHeaders.Defaults;
        _host = current?.Database.Host ?? string.Empty;
        _port = (current?.Database.Port ?? 5432).ToString(CultureInfo.InvariantCulture);
        _databaseName = current?.Database.Name ?? string.Empty;
        _user = current?.Database.User ?? string.Empty;
        _spreadsheetId = current?.Sheet.SpreadsheetId ?? string.Empty;
        _tabName = current?.Sheet.TabName ?? SheetHeaders.DefaultTabName;
        _keyPath = current?.Sheet.ServiceAccountKeyPath ?? string.Empty;
        _sheetTimeZone = current?.Sheet.TimeZone ?? string.Empty;
        _headerTimestamp = headers.Timestamp;
        _headerVehicle = headers.Vehicle;
        _headerCategory = headers.Category;
        _headerDescription = headers.Description;
        _headerUrgency = headers.Urgency;
        _headerAttachment = headers.Attachment;
        _formUrlTemplate = current?.FormUrlTemplate ?? string.Empty;
        _autoMinutes = (current?.ImportAutoMinutes ?? 5).ToString(CultureInfo.InvariantCulture);
        _staleHours = (current?.StaleHours ?? 4).ToString(CultureInfo.InvariantCulture);
        _displayTimeZone = current?.DisplayTimeZone ?? string.Empty;
        if (state.StartupError is { } startup)
        {
            _statusText = Message(startup);
            _statusIsError = true;
            if (startup == ErrorCode.SettingsInvalid && current is not null)
            {
                _errors = ToErrors(SettingsRules.Validate(current));
            }
        }
    }

    // Anyone may fill the settings while the application has no database connection (nobody can sign in then);
    // once it is connected, only an administrator may change them.
    public bool CanEdit => _state.Store is null || _session.Can(PermissionAction.ManageSettings);

    // Shows a problem found after saving, for example a database that cannot be reached.
    public void ShowError(ErrorCode code) => Fail(code);

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set => SetProperty(ref _statusIsError, value);
    }

    // Messages by settings field name, for example Errors["database.host"].
    public IReadOnlyDictionary<string, string> Errors
    {
        get => _errors;
        private set => SetProperty(ref _errors, value);
    }

    public string Host
    {
        get => _host;
        set => SetProperty(ref _host, value);
    }

    public string Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public string DatabaseName
    {
        get => _databaseName;
        set => SetProperty(ref _databaseName, value);
    }

    public string User
    {
        get => _user;
        set => SetProperty(ref _user, value);
    }

    public string SpreadsheetId
    {
        get => _spreadsheetId;
        set => SetProperty(ref _spreadsheetId, value);
    }

    public string TabName
    {
        get => _tabName;
        set => SetProperty(ref _tabName, value);
    }

    public string KeyPath
    {
        get => _keyPath;
        set => SetProperty(ref _keyPath, value);
    }

    public string SheetTimeZone
    {
        get => _sheetTimeZone;
        set => SetProperty(ref _sheetTimeZone, value);
    }

    public string HeaderTimestamp
    {
        get => _headerTimestamp;
        set => SetProperty(ref _headerTimestamp, value);
    }

    public string HeaderVehicle
    {
        get => _headerVehicle;
        set => SetProperty(ref _headerVehicle, value);
    }

    public string HeaderCategory
    {
        get => _headerCategory;
        set => SetProperty(ref _headerCategory, value);
    }

    public string HeaderDescription
    {
        get => _headerDescription;
        set => SetProperty(ref _headerDescription, value);
    }

    public string HeaderUrgency
    {
        get => _headerUrgency;
        set => SetProperty(ref _headerUrgency, value);
    }

    public string HeaderAttachment
    {
        get => _headerAttachment;
        set => SetProperty(ref _headerAttachment, value);
    }

    public string FormUrlTemplate
    {
        get => _formUrlTemplate;
        set => SetProperty(ref _formUrlTemplate, value);
    }

    public string AutoMinutes
    {
        get => _autoMinutes;
        set => SetProperty(ref _autoMinutes, value);
    }

    public string StaleHours
    {
        get => _staleHours;
        set => SetProperty(ref _staleHours, value);
    }

    public string DisplayTimeZone
    {
        get => _displayTimeZone;
        set => SetProperty(ref _displayTimeZone, value);
    }

    // Checks the connection and the schema version with the typed values; the password may stay empty
    // when the saved one is kept. The three database failures give three different messages.
    public Task<CommandResult> TestDatabase(string? password) => Run(async () =>
    {
        var (settings, plain) = Build(password);
        var issues = SettingsRules.Validate(settings);
        Errors = ToErrors(issues);
        if (issues.Any(i => i.Field.StartsWith("database.", StringComparison.Ordinal)))
        {
            return Fail(ErrorCode.SettingsInvalid);
        }

        try
        {
            await using var opened = await _openStore(ConnectionStrings.Build(settings.Database, plain));
        }
        catch (FleetStoreException ex)
        {
            return Fail(ex.Code);
        }

        StatusText = Translator.T(Locale.Ru, MessageKey.Settings_TestOk);
        StatusIsError = false;
        return CommandResult.Success;
    });

    public Task<CommandResult> Save(string? password) => Run(() =>
    {
        var (settings, plain) = Build(password);
        var issues = SettingsRules.Validate(settings);
        Errors = ToErrors(issues);
        if (issues.Count > 0)
        {
            return Task.FromResult(Fail(ErrorCode.SettingsInvalid));
        }

        _store.Save(settings, plain);
        var saved = _store.Load();
        if (saved.Status == SettingsLoadStatus.Ok)
        {
            _state.Settings = saved.Settings;
        }

        _audit.Record("settings.saved", _session.User?.Id);
        StatusText = Translator.T(Locale.Ru, MessageKey.Settings_Saved);
        StatusIsError = false;
        return Task.FromResult(CommandResult.Success);
    });

    private static Dictionary<string, string> ToErrors(IReadOnlyList<SettingsIssue> issues) =>
        issues.ToDictionary(i => i.Field, i => Message(i.Code), StringComparer.Ordinal);

    private static int ParseNumber(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1;

    private CommandResult Fail(ErrorCode code)
    {
        StatusText = Message(code);
        StatusIsError = true;
        return CommandResult.Failed(code);
    }

    // The password typed now, or the saved one when the box stays empty. The protected field only has to be
    // non-empty for the rules; the store protects the real value when it writes the file.
    private (AppSettings Settings, string Plain) Build(string? password)
    {
        var plain = string.IsNullOrEmpty(password) ? SavedPassword() : password;
        var sheetZone = SheetTimeZone.Trim();
        var settings = new AppSettings(
            new DatabaseSettings(Host.Trim(), ParseNumber(Port), DatabaseName.Trim(), User.Trim(), plain.Length > 0 ? "set" : string.Empty),
            new SheetSettings(
                SpreadsheetId.Trim(),
                TabName.Trim(),
                KeyPath.Trim(),
                sheetZone,
                new SheetHeaderNames(
                    HeaderTimestamp.Trim(),
                    HeaderVehicle.Trim(),
                    HeaderCategory.Trim(),
                    HeaderDescription.Trim(),
                    HeaderUrgency.Trim(),
                    HeaderAttachment.Trim())),
            FormUrlTemplate.Trim(),
            ParseNumber(AutoMinutes),
            ParseNumber(StaleHours),
            string.IsNullOrWhiteSpace(DisplayTimeZone) ? sheetZone : DisplayTimeZone.Trim());
        return (settings, plain);
    }

    private string SavedPassword()
    {
        var blob = _state.Settings?.Database.PasswordProtected;
        if (string.IsNullOrEmpty(blob))
        {
            return string.Empty;
        }

        try
        {
            return _protector.Unprotect(blob);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return string.Empty;
        }
    }

    private async Task<CommandResult> Run(Func<Task<CommandResult>> action)
    {
        if (!CanEdit || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        StatusText = string.Empty;
        StatusIsError = false;
        try
        {
            return await action();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
