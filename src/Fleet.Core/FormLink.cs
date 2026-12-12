namespace Fleet.Core;

public static class FormLink
{
    public const string Placeholder = "{fleetNumber}";

    // Puts the percent-encoded fleet number into the form address. The template must hold the placeholder
    // and the result must stay an https address; otherwise the settings are at fault.
    public static Result<string> Build(string? template, string? fleetNumber)
    {
        if (string.IsNullOrWhiteSpace(template) || !template.Contains(Placeholder, StringComparison.Ordinal))
        {
            return new Result<string>(null, ErrorCode.SettingsInvalid);
        }

        var url = template.Replace(Placeholder, Uri.EscapeDataString(fleetNumber ?? string.Empty), StringComparison.Ordinal);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            ? new Result<string>(url, null)
            : new Result<string>(null, ErrorCode.SettingsInvalid);
    }
}
