namespace Fleet.Core;

public static class SafeLink
{
    private const int MaxLength = 500;

    public static bool TryNormalize(string? url, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrEmpty(url) || url.Length > MaxLength)
        {
            return false;
        }

        foreach (var ch in url)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch) || ch == '\\')
            {
                return false;
            }
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || uri.UserInfo.Length > 0
            || uri.Port != 443)
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is not ("drive.google.com" or "docs.google.com"))
        {
            return false;
        }

        normalized = uri.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.Fragment, UriFormat.UriEscaped);
        return true;
    }
}
