using Fleet.Core;
using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeSettingsStore : ISettingsStore
{
    public SettingsLoad Next { get; set; } = new(SettingsLoadStatus.Missing, null);

    public List<(AppSettings Settings, string Password)> Saved { get; } = new();

    public SettingsLoad Load() => Next;

    public void Save(AppSettings settings, string databasePassword)
    {
        Saved.Add((settings, databasePassword));
        Next = new SettingsLoad(
            SettingsLoadStatus.Ok,
            settings with { Database = settings.Database with { PasswordProtected = new FakeProtector().Protect(databasePassword) } });
    }
}
