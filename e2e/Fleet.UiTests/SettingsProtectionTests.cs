using System.Security.Cryptography;
using System.Text;
using Fleet.App.Services;
using Fleet.Core;
using Fleet.Presentation;

namespace Fleet.UiTests;

public class SettingsProtectionTests
{
    private const string Password = "S3cret-Passw0rd!";

    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), "fleet-settings-" + Guid.NewGuid().ToString("N"), "settings.json");

    private static AppSettings Settings() => new(
        new DatabaseSettings("db.local", 5432, "fleet", "fleet_user", "ignored"),
        new SheetSettings("sheet-id", "tab", "key.json", "Asia/Novokuznetsk", SheetHeaders.Defaults),
        "https://forms.example/x?fleet={fleetNumber}",
        5,
        4,
        "Asia/Novokuznetsk");

    [Fact]
    public void S0A_14_The_password_is_stored_only_as_a_dpapi_blob_and_comes_back_the_same()
    {
        var path = TempFile();
        var protector = new DpapiProtector();
        var store = new JsonSettingsStore(protector, path);

        store.Save(Settings(), Password);

        Assert.DoesNotContain(Password, File.ReadAllText(path), StringComparison.Ordinal);
        var load = store.Load();
        Assert.Equal(SettingsLoadStatus.Ok, load.Status);
        var blob = load.Settings!.Database.PasswordProtected;
        Assert.NotEqual(Password, blob);
        Assert.NotEqual("ignored", blob);
        Assert.Equal(Password, protector.Unprotect(blob));
        Assert.True(Convert.FromBase64String(blob).AsSpan().IndexOf(Encoding.UTF8.GetBytes(Password)) < 0);
    }

    [Fact]
    public void S1_10_The_saved_file_holds_no_plain_password()
    {
        var path = TempFile();
        new JsonSettingsStore(new DpapiProtector(), path).Save(Settings(), Password);

        var text = File.ReadAllText(path);

        Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
        Assert.Contains("passwordProtected", text, StringComparison.Ordinal);
    }

    [Fact]
    public void S1_11_A_file_without_optional_values_gets_the_defaults()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ \"database\": { \"host\": \"h\" } }");

        var settings = new JsonSettingsStore(new DpapiProtector(), path).Load().Settings!;

        Assert.Equal(5432, settings.Database.Port);
        Assert.Equal(SheetHeaders.DefaultTabName, settings.Sheet.TabName);
        Assert.Equal(SheetHeaders.Defaults, settings.Sheet.Headers);
        Assert.Equal(5, settings.ImportAutoMinutes);
        Assert.Equal(4, settings.StaleHours);
        Assert.Equal(string.Empty, settings.DisplayTimeZone);
    }

    [Fact]
    public void S0A_14_A_tampered_blob_is_not_accepted()
    {
        var protector = new DpapiProtector();
        var bytes = Convert.FromBase64String(protector.Protect(Password));
        bytes[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void S0A_14_Settings_round_trip_through_the_file()
    {
        var path = TempFile();
        var store = new JsonSettingsStore(new DpapiProtector(), path);
        var settings = Settings();

        store.Save(settings, Password);
        var loaded = store.Load().Settings!;

        Assert.Equal(settings.Database with { PasswordProtected = loaded.Database.PasswordProtected }, loaded.Database);
        Assert.Equal(settings.Sheet, loaded.Sheet);
        Assert.Equal(settings.FormUrlTemplate, loaded.FormUrlTemplate);
        Assert.Equal(settings.ImportAutoMinutes, loaded.ImportAutoMinutes);
        Assert.Equal(settings.StaleHours, loaded.StaleHours);
        Assert.Equal(settings.DisplayTimeZone, loaded.DisplayTimeZone);
    }

    [Fact]
    public void S1_11_A_missing_file_reports_missing()
    {
        var store = new JsonSettingsStore(new DpapiProtector(), TempFile());

        Assert.Equal(SettingsLoadStatus.Missing, store.Load().Status);
    }

    [Fact]
    public void S1_11_A_corrupt_file_is_moved_aside_and_reported()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");
        var store = new JsonSettingsStore(new DpapiProtector(), path);

        var load = store.Load();

        Assert.Equal(SettingsLoadStatus.Corrupt, load.Status);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(path + ".bad"));
    }
}
