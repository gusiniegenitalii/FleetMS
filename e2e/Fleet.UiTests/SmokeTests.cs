using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class SmokeTests
{
    [Fact]
    public void S0B_5_The_published_app_opens_its_main_window_and_exits_with_zero()
    {
        using var host = AppHost.Start();

        var window = host.MainWindow(TimeSpan.FromSeconds(10));

        Assert.Equal("MainWindow", window.AutomationId);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Title_Main), window.Title);
        Assert.Equal(0, host.CloseAndWait(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void S0A_2_The_empty_window_has_the_title_from_the_dictionary()
    {
        using var host = AppHost.Start();

        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Title_Main), host.MainWindow().Title);
    }
}
