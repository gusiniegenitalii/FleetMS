using System.Windows;
using Fleet.App.Services;
using Fleet.App.Views;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.Jobs;
using Fleet.Presentation.ViewModels;
using Fleet.Sheets;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace Fleet.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private StartupFlow? _startup;
    private WindowNavigator? _navigator;
    private AppState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Logger = LogSetup.Create();

        // Only the exception type is logged: messages may carry user data or connection details.
        DispatcherUnhandledException += (_, args) => Log.Error("unhandled {ExceptionType}", args.Exception.GetType().Name);

        var services = new ServiceCollection();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ISheetSource>(_ =>
            Environment.GetEnvironmentVariable(TestSheetSource.EnvironmentVariable) is { Length: > 0 } testSheet
                ? (ISheetSource)new TestSheetSource(testSheet)
                : new GoogleSheetSource());
        services.AddSingleton<ISecretProtector, DpapiProtector>();
        services.AddSingleton<ISettingsStore>(provider => new JsonSettingsStore(provider.GetRequiredService<ISecretProtector>()));
        services.AddSingleton<IDialogs, WindowsDialogs>();
        services.AddSingleton<IFileSaver, WindowsFileSaver>();
        services.AddSingleton<ILauncher, WindowsLauncher>();
        services.AddSingleton<Session>();
        services.AddSingleton<LoginThrottle>();
        services.AddSingleton<AppState>();
        services.AddSingleton<IAuditLog>(_ => new SerilogAuditLog(Log.Logger));
        services.AddSingleton<WindowNavigator>();
        services.AddSingleton<INavigator>(provider => provider.GetRequiredService<WindowNavigator>());
        _services = services.BuildServiceProvider();

        var session = _services.GetRequiredService<Session>();
        var throttle = _services.GetRequiredService<LoginThrottle>();
        var clock = _services.GetRequiredService<IClock>();
        var audit = _services.GetRequiredService<IAuditLog>();
        var protector = _services.GetRequiredService<ISecretProtector>();
        var settings = _services.GetRequiredService<ISettingsStore>();
        var state = _state = _services.GetRequiredService<AppState>();
        var navigator = _navigator = _services.GetRequiredService<WindowNavigator>();
        Func<string, Task<IFleetStore>> openStore = async connection => await FleetStore.Open(connection);

        navigator.Register(WindowKind.Settings, () =>
        {
            var model = new SettingsViewModel(session, state, settings, protector, audit, openStore);
            return new SettingsWindow(() => _ = OnSettingsSaved(model)) { DataContext = model };
        });
        navigator.Register(WindowKind.FirstRun, () =>
            new FirstRunWindow { DataContext = new FirstRunViewModel(state.Store!, clock, navigator, audit) });
        navigator.Register(WindowKind.Login, () =>
            new LoginWindow { DataContext = new LoginViewModel(state.Store!, session, throttle, clock, navigator, audit) });
        var dialogs = _services.GetRequiredService<IDialogs>();
        var saver = _services.GetRequiredService<IFileSaver>();
        navigator.Register(WindowKind.Main, () =>
        {
            var store = state.Store!;
            var vehicles = new VehiclesViewModel(session, store, clock, dialogs);
            var import = new ImportService(_services.GetRequiredService<ISheetSource>(), store, state, clock);
            var details = new RequestDetailsViewModel(session, state, store, clock, _services.GetRequiredService<ILauncher>());
            var shell = new ShellViewModel(session, navigator, audit);
            var window = new MainWindow(
                shell,
                new RequestsViewModel(session, state, store, details),
                new UsersViewModel(session, store, clock, audit),
                vehicles,
                new CategoriesViewModel(session, store),
                new ImportViewModel(session, state, store, clock, import),
                new HistoryViewModel(session, state, store, clock, saver),
                new NotificationsViewModel(session, state, store, clock, shell),
                new AnalyticsViewModel(session, state, store, clock, saver),
                vehicle => new VehicleEditViewModel(vehicles, session, clock, vehicle),
                vehicle => new VehicleQrViewModel(session, state, saver, vehicle),
                vehicle => new VehicleDetailsViewModel(session, state, store, clock, vehicle));
            var job = new ImportJob(import, state, session, clock, TimeProvider.System);
            var stale = new StaleJob(store, state, clock, TimeProvider.System);
            var poller = new NotificationPoller(store, session, shell, TimeProvider.System);
            window.Loaded += (_, _) =>
            {
                job.Start();
                stale.Start();
                poller.Start();
                _ = poller.Tick();
            };
            window.Closed += (_, _) =>
            {
                job.Dispose();
                stale.Dispose();
                poller.Dispose();
            };
            return window;
        });

        _startup = new StartupFlow(settings, protector, openStore, navigator, state);
        Log.Information("app.start");
        _ = RunStartup();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("app.stop");
        Log.CloseAndFlush();
        _services?.Dispose();
        base.OnExit(e);
    }

    private async Task<StartupResult?> RunStartup()
    {
        try
        {
            return await _startup!.Run();
        }
        catch (Exception ex)
        {
            // An unexpected failure must not leave the user without a window: fall back to the settings window.
            Log.Error("startup failed {ExceptionType}", ex.GetType().Name);
            _navigator!.Show(WindowKind.Settings);
            return null;
        }
    }

    // After the settings were saved while the database was not connected, the start sequence continues.
    private async Task OnSettingsSaved(SettingsViewModel model)
    {
        if (_state!.Store is not null)
        {
            return;
        }

        var result = await RunStartup();
        if (result is { Step: StartupStep.Settings, Error: { } code })
        {
            model.ShowError(code);
        }
    }
}
