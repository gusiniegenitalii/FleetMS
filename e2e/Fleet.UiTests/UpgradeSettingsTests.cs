using Fleet.App.Services;
using Fleet.Core;

namespace Fleet.UiTests;

public class UpgradeSettingsTests
{
    private static string Fixture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fleet.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory!.FullName, "tests", "Fleet.Tests", "Fixtures", "release-1", "settings.json");
    }

    [Fact]
    public void SE_7_The_settings_file_of_the_previous_release_loads_with_defaults_for_what_it_lacks()
    {
        var copy = Path.Combine(Path.GetTempPath(), "fleet-upgrade-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(Fixture(), copy);

        var load = new JsonSettingsStore(new DpapiProtector(), copy).Load();

        Assert.NotNull(load.Settings);
        var settings = load.Settings!;
        Assert.Empty(SettingsRules.Validate(settings));
        Assert.Equal("db.example", settings.Database.Host);
        Assert.Equal("sheet-id", settings.Sheet.SpreadsheetId);
        Assert.Equal(SheetHeaders.DefaultTabName, settings.Sheet.TabName);
        Assert.Equal(5, settings.ImportAutoMinutes);
        Assert.Equal(4, settings.StaleHours);
        Assert.Equal(settings.Sheet.TimeZone, settings.DisplayTimeZone);
        Assert.True(File.Exists(copy));
    }
}
