using Fleet.Core;

namespace Fleet.Tests;

public class SafeLinkTests
{
    [Theory]
    [InlineData("https://drive.google.com/file/d/1/view")]
    [InlineData("https://docs.google.com/document/d/1")]
    [InlineData("HTTPS://Drive.Google.com/x")]
    [InlineData("https://drive.google.com:443/x")]
    [InlineData("https://drive.google.com")]
    public void S0A_12_Accepts_google_drive_and_docs_links(string url) =>
        Assert.True(SafeLink.TryNormalize(url, out _));

    [Theory]
    [InlineData("https://drive.google.com/file/d/1/view#frag", "https://drive.google.com/file/d/1/view")]
    [InlineData("https://drive.google.com:443/x", "https://drive.google.com/x")]
    [InlineData("https://drive.google.com", "https://drive.google.com/")]
    public void S0A_12_Normalizes_without_fragment_and_default_port(string url, string expected)
    {
        Assert.True(SafeLink.TryNormalize(url, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("http://drive.google.com/x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///c:/x")]
    [InlineData("https://evil.example")]
    [InlineData("https://drive.google.com.evil.example/x")]
    [InlineData("https://user:pw@drive.google.com/x")]
    [InlineData("https://drive.google.com/a\u0007b")]
    [InlineData("https://drive.google.com/a\tb")]
    [InlineData("https://drive.google.com/a b")]
    [InlineData("https://drive.google.com:8443/x")]
    [InlineData("https://www.drive.google.com/x")]
    [InlineData("https://drive.google.com\\@evil.example")]
    [InlineData("https://drive.google.com./x")]
    [InlineData("//drive.google.com/x")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void S0A_12_Rejects_everything_else(string? url) =>
        Assert.False(SafeLink.TryNormalize(url, out _));

    [Fact]
    public void S0A_12_Length_limit_is_500_characters()
    {
        var prefix = "https://drive.google.com/";
        var atLimit = prefix + new string('a', 500 - prefix.Length);
        Assert.True(SafeLink.TryNormalize(atLimit, out _));
        Assert.False(SafeLink.TryNormalize(atLimit + "a", out _));
    }
}
