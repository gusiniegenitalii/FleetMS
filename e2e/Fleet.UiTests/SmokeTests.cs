using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class SmokeTests
{
    [Fact]
    public void S0B_5_The_published_app_starts_opens_the_settings_window_without_settings_and_exits_with_zero()
    {
        using var host = AppHost.Start();

        var window = host.WaitWindow("SettingsWindow");

        Assert.Equal("SettingsWindow", window.AutomationId);
        Assert.Equal(0, host.CloseAndWait(TimeSpan.FromSeconds(10)));
    }
}
