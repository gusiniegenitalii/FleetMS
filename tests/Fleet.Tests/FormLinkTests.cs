using Fleet.Core;

namespace Fleet.Tests;

public class FormLinkTests
{
    private const string Template = "https://forms.example/x?fleet={fleetNumber}&v=1";

    [Theory]
    [InlineData("31", "31")]
    [InlineData("31 A", "31%20A")]
    [InlineData("A&B", "A%26B")]
    [InlineData("a=b", "a%3Db")]
    [InlineData("#1", "%231")]
    [InlineData("\u043D\u043E\u043C\u0435\u0440", "%D0%BD%D0%BE%D0%BC%D0%B5%D1%80")]
    [InlineData("\U0001F600", "%F0%9F%98%80")]
    [InlineData("", "")]
    public void S2_8_The_fleet_number_is_percent_encoded(string fleetNumber, string encoded)
    {
        var result = FormLink.Build(Template, fleetNumber);

        Assert.True(result.IsOk);
        Assert.Equal($"https://forms.example/x?fleet={encoded}&v=1", result.Value);
        Assert.StartsWith("https://", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void S2_8_A_null_fleet_number_gives_an_empty_value()
    {
        Assert.Equal("https://forms.example/x?fleet=&v=1", FormLink.Build(Template, null).Value);
    }

    [Theory]
    [InlineData("https://forms.example/x?fleet=1")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void S2_8_A_template_without_the_placeholder_is_an_error(string? template)
    {
        var result = FormLink.Build(template, "31");

        Assert.False(result.IsOk);
        Assert.Equal(ErrorCode.SettingsInvalid, result.Error);
    }

    [Theory]
    [InlineData("http://forms.example/x?fleet={fleetNumber}")]
    [InlineData("ftp://forms.example/{fleetNumber}")]
    [InlineData("not a url {fleetNumber}")]
    public void S2_8_A_result_that_is_not_https_is_an_error(string template)
    {
        var result = FormLink.Build(template, "31");

        Assert.False(result.IsOk);
        Assert.Equal(ErrorCode.SettingsInvalid, result.Error);
    }

    [Fact]
    public void S2_8_The_placeholder_may_stand_in_the_path()
    {
        Assert.Equal("https://forms.example/31%20A/view", FormLink.Build("https://forms.example/{fleetNumber}/view", "31 A").Value);
    }
}
