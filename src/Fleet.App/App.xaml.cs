using System.Windows;
using Fleet.App.Services;
using Fleet.App.Views;
using Fleet.Presentation;
using Fleet.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace Fleet.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Logger = LogSetup.Create();

        // Only the exception type is logged: messages may carry user data or connection details.
        DispatcherUnhandledException += (_, args) => Log.Error("unhandled {ExceptionType}", args.Exception.GetType().Name);

        var services = new ServiceCollection();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ISecretProtector, DpapiProtector>();
        services.AddSingleton<ISettingsStore>(provider => new JsonSettingsStore(provider.GetRequiredService<ISecretProtector>()));
        services.AddSingleton<IDialogs, WindowsDialogs>();
        services.AddSingleton<IFileSaver, WindowsFileSaver>();
        services.AddSingleton<ILauncher, WindowsLauncher>();
        services.AddSingleton<ShellViewModel>();
        _services = services.BuildServiceProvider();

        Log.Information("app.start");
        var window = new MainWindow { DataContext = _services.GetRequiredService<ShellViewModel>() };
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("app.stop");
        Log.CloseAndFlush();
        _services?.Dispose();
        base.OnExit(e);
    }
}
