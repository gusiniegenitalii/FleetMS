using System.Security.Cryptography;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;
using Npgsql;

namespace Fleet.Presentation;

// What the windows share once the application is running.
public sealed class AppState
{
    public AppSettings? Settings { get; set; }

    public IFleetStore? Store { get; set; }

    // Why the settings window was opened at start (null when there was no problem to show).
    public ErrorCode? StartupError { get; set; }
}

public static class ConnectionStrings
{
    public static string Build(DatabaseSettings database, string password)
    {
        ArgumentNullException.ThrowIfNull(database);
        return new NpgsqlConnectionStringBuilder
        {
            Host = database.Host,
            Port = database.Port,
            Database = database.Name,
            Username = database.User,
            Password = password,
            Timeout = 5,
        }.ConnectionString;
    }
}

public enum StartupStep
{
    Settings,
    FirstRun,
    Login,
}

public sealed record StartupResult(StartupStep Step, ErrorCode? Error);

// The start sequence: settings, then the database, then the first administrator or the login window.
public sealed class StartupFlow
{
    private readonly ISettingsStore _settings;
    private readonly ISecretProtector _protector;
    private readonly Func<string, Task<IFleetStore>> _openStore;
    private readonly INavigator _navigator;
    private readonly AppState _state;

    public StartupFlow(
        ISettingsStore settings,
        ISecretProtector protector,
        Func<string, Task<IFleetStore>> openStore,
        INavigator navigator,
        AppState state)
    {
        _settings = settings;
        _protector = protector;
        _openStore = openStore;
        _navigator = navigator;
        _state = state;
    }

    private static readonly MessageKey[] DefaultCategoryKeys =
    {
        MessageKey.Seed_Category_Engine,
        MessageKey.Seed_Category_Transmission,
        MessageKey.Seed_Category_Brakes,
        MessageKey.Seed_Category_Suspension,
        MessageKey.Seed_Category_Electrics,
        MessageKey.Seed_Category_Body,
        MessageKey.Seed_Category_Other,
    };

    private static readonly IReadOnlyList<string> DefaultCategoryNames =
        DefaultCategoryKeys.Select(key => Translator.T(Locale.Ru, key)).ToList();

    public async Task<StartupResult> Run()
    {
        var load = _settings.Load();
        if (load.Status != SettingsLoadStatus.Ok || load.Settings is null)
        {
            return Open(StartupStep.Settings, null);
        }

        if (SettingsRules.Validate(load.Settings).Count > 0)
        {
            // The window opens filled with what the file holds and lists every wrong value, not only the first.
            _state.Settings = load.Settings;
            return Open(StartupStep.Settings, ErrorCode.SettingsInvalid);
        }

        string password;
        try
        {
            password = _protector.Unprotect(load.Settings.Database.PasswordProtected);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Open(StartupStep.Settings, ErrorCode.SettingsInvalid);
        }

        IFleetStore store;
        try
        {
            store = await _openStore(ConnectionStrings.Build(load.Settings.Database, password));
            await Seed.EnsureCategories(store, DefaultCategoryNames);
        }
        catch (FleetStoreException ex)
        {
            _state.Settings = load.Settings;
            return Open(StartupStep.Settings, ex.Code);
        }

        _state.Settings = load.Settings;
        _state.Store = store;
        return Open(await store.CountUsers() == 0 ? StartupStep.FirstRun : StartupStep.Login, null);
    }

    private StartupResult Open(StartupStep step, ErrorCode? error)
    {
        _state.StartupError = error;
        var window = step switch
        {
            StartupStep.Settings => WindowKind.Settings,
            StartupStep.FirstRun => WindowKind.FirstRun,
            _ => WindowKind.Login,
        };
        _navigator.Show(window);
        _navigator.CloseAllExcept(window);
        return new StartupResult(step, error);
    }
}
