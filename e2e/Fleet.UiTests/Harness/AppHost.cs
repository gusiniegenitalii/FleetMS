using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

namespace Fleet.UiTests.Harness;

// Starts the published Fleet.exe with its own settings file and finds its windows through UI Automation.
public sealed class AppHost : IDisposable
{
    private readonly string _directory;

    private AppHost(string directory, string settingsPath, Process process, Application application, UIA3Automation automation)
    {
        _directory = directory;
        Process = process;
        SettingsPath = settingsPath;
        Application = application;
        Automation = automation;
    }

    public string SettingsPath { get; }

    public Process Process { get; }

    public Application Application { get; }

    public UIA3Automation Automation { get; }

    // FLEET_APP_PATH wins; otherwise the build output under artifacts/app is used.
    public static string FindApp()
    {
        var custom = Environment.GetEnvironmentVariable("FLEET_APP_PATH");
        if (!string.IsNullOrWhiteSpace(custom))
        {
            return custom;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fleet.sln")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory?.FullName ?? string.Empty, "artifacts", "app", "Fleet.exe");
        return File.Exists(path) ? path : throw new FileNotFoundException($"{path} was not found. Run the build task first.");
    }

    // settingsJson null means that no settings file exists yet.
    public static AppHost Start(string? settingsJson = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "fleet-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var settingsPath = Path.Combine(directory, "settings.json");
        if (settingsJson is not null)
        {
            File.WriteAllText(settingsPath, settingsJson);
        }

        var app = FindApp();
        var info = new ProcessStartInfo(app) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app)! };
        info.Environment["FLEET_SETTINGS_PATH"] = settingsPath;
        var process = Process.Start(info) ?? throw new InvalidOperationException("The application did not start.");
        return new AppHost(directory, settingsPath, process, Application.Attach(process.Id), new UIA3Automation());
    }

    public Window MainWindow(TimeSpan? timeout = null) =>
        Application.GetMainWindow(Automation, timeout ?? TimeSpan.FromSeconds(10))
        ?? throw new TimeoutException("The main window did not appear.");

    // Closes the main window the way a user does and returns the exit code.
    public int CloseAndWait(TimeSpan timeout)
    {
        MainWindow(timeout).Close();
        return Process.WaitForExit(timeout) ? Process.ExitCode : throw new TimeoutException("The process did not exit.");
    }

    public void Dispose()
    {
        // The process is stopped first: disposing the FlaUI application releases the process object.
        if (!Process.HasExited)
        {
            Process.Kill(entireProcessTree: true);
            Process.WaitForExit(TimeSpan.FromSeconds(5));
        }

        Automation.Dispose();
        Application.Dispose();
        Process.Dispose();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A log or settings file may still be locked for a moment; the temp folder is cleaned later.
        }
    }
}
