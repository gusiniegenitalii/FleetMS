using System.Text.Json;
using Fleet.App.Services;
using Fleet.Presentation;

namespace Fleet.UiTests;

public class LoggingTests
{
    private sealed class QuietDialog : IFaultDialog
    {
        public Task ShowDatabaseUnavailable(string text, Func<Task<bool>> retry) => Task.CompletedTask;

        public void ShowUnexpected(string text)
        {
        }
    }

    private static string TempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "fleet-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string FileFor(string directory, DateTime day) => Path.Combine(directory, "fleet-" + day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".log");

    private static string[] Lines(string directory) =>
        Directory.GetFiles(directory, "fleet-*.log").SelectMany(File.ReadAllLines).ToArray();

    [Fact]
    public void SE_2_The_log_is_json_with_level_utc_time_and_event_in_a_daily_file()
    {
        var directory = TempDirectory();
        using (var log = LogSetup.Create(directory))
        {
            log.Information("app.start");
            log.Error("app.unhandled {ExceptionType}", "InvalidOperationException");
        }

        var file = Assert.Single(Directory.GetFiles(directory));
        Assert.Equal(Path.GetFileName(FileFor(directory, DateTime.Now)), Path.GetFileName(file));
        var entries = Lines(directory).Select(line => JsonDocument.Parse(line).RootElement).ToList();
        Assert.Equal(2, entries.Count);
        foreach (var entry in entries)
        {
            Assert.EndsWith("Z", entry.GetProperty("@t").GetString(), StringComparison.Ordinal);
        }

        Assert.Equal("app.start", entries[0].GetProperty("@mt").GetString());
        Assert.False(entries[0].TryGetProperty("@l", out _));
        Assert.Equal("Error", entries[1].GetProperty("@l").GetString());
        Assert.Equal("InvalidOperationException", entries[1].GetProperty("ExceptionType").GetString());
    }

    [Fact]
    public void SE_2_Files_older_than_14_days_are_deleted_and_recent_ones_stay()
    {
        var directory = TempDirectory();
        var old = FileFor(directory, DateTime.Now.AddDays(-40));
        var recent = FileFor(directory, DateTime.Now.AddDays(-3));
        File.WriteAllText(old, "{}\n");
        File.WriteAllText(recent, "{}\n");

        using (var log = LogSetup.Create(directory))
        {
            log.Information("app.start");
        }

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public async Task SE_2_Secret_values_and_user_data_do_not_reach_the_log()
    {
        const string secret = "SECRET-PASSWORD-4711";
        var directory = TempDirectory();
        using (var log = LogSetup.Create(directory))
        {
            var handler = new FaultHandler(log, new QuietDialog());
            new SerilogAuditLog(log).Record("login.failed", 5);
            await handler.Handle(new InvalidOperationException(secret + " key.json"), false, () => Task.FromResult(true));
            await handler.Handle(new Fleet.Data.FleetStoreException(Fleet.Core.ErrorCode.DatabaseUnavailable, "host=" + secret, new InvalidOperationException(secret)), false, () => Task.FromResult(true));
            await Background.Run("job", () => throw new InvalidOperationException(secret), log);
            log.Information("app.version {Version} {SchemaVersion}", AppInfo.Version, 1);
        }

        var text = string.Join('\n', Lines(directory));
        Assert.NotEmpty(text);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain("key.json", text, StringComparison.Ordinal);
        Assert.Contains("login.failed", text, StringComparison.Ordinal);
        Assert.Contains("db.unavailable", text, StringComparison.Ordinal);
    }
}
