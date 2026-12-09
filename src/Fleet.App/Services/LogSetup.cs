using Serilog;
using Serilog.Core;
using Serilog.Formatting.Compact;

namespace Fleet.App.Services;

public static class LogSetup
{
    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fleet", "logs");

    // Structured JSON (level, UTC time, event), one file per day, files older than 14 days are deleted.
    public static Logger Create(string? directory = null) =>
        new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                new CompactJsonFormatter(),
                Path.Combine(directory ?? DefaultDirectory(), "fleet-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileTimeLimit: TimeSpan.FromDays(14),
                shared: true)
            .CreateLogger();
}
