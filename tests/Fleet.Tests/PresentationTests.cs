using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.Tests;

public class PresentationTests
{
    [Fact]
    public void Translator_rejects_an_unknown_locale_and_a_missing_key()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Translator.T((Locale)9, MessageKey.Title_Main));
        Assert.Throws<KeyNotFoundException>(() => Translator.T(Locale.Ru, (MessageKey)9999));
        Assert.Throws<ArgumentNullException>(() => Translator.T(Locale.Ru, MessageKey.Title_Main, null!));
    }

    [Fact]
    public void Translator_replaces_known_placeholders_and_keeps_unknown_ones()
    {
        var both = Translator.T(Locale.Ru, MessageKey.Pager_Page, ("page", 3), ("count", 7));
        Assert.DoesNotContain('{', both);

        var partial = Translator.T(Locale.Ru, MessageKey.Pager_Page, ("page", 3));
        Assert.Contains("{count}", partial, StringComparison.Ordinal);

        var empty = Translator.T(Locale.Ru, MessageKey.Pager_Page, ("page", null), ("count", 1));
        Assert.DoesNotContain("{page}", empty, StringComparison.Ordinal);
    }

    [Fact]
    public void View_models_expose_the_dictionary_to_bindings()
    {
        var shell = new ShellViewModel(new Session(), new Helpers.FakeNavigator(), new Helpers.FakeAudit());
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Title_Main), shell.Texts[MessageKey.Title_Main]);
    }

    [Fact]
    public void System_clock_returns_utc_time()
    {
        var before = DateTimeOffset.UtcNow;
        var now = new SystemClock().Now;
        Assert.Equal(TimeSpan.Zero, now.Offset);
        Assert.InRange(now, before, before.AddMinutes(1));
    }

    [Fact]
    public void Settings_load_results_compare_by_value()
    {
        Assert.Equal(new SettingsLoad(SettingsLoadStatus.Missing, null), new SettingsLoad(SettingsLoadStatus.Missing, null));
        Assert.NotEqual(new SettingsLoad(SettingsLoadStatus.Missing, null), new SettingsLoad(SettingsLoadStatus.Corrupt, null));
        Assert.Equal(SettingsLoadStatus.Ok, new SettingsLoad(SettingsLoadStatus.Ok, null).Status);
    }
}
