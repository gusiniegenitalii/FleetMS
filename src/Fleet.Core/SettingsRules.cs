namespace Fleet.Core;

public static class SettingsRules
{
    private const string Placeholder = "{fleetNumber}";

    public static IReadOnlyList<SettingsIssue> Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var issues = new List<SettingsIssue>();

        void Check(bool valid, string field)
        {
            if (!valid)
            {
                issues.Add(new SettingsIssue(field, ErrorCode.SettingsInvalid));
            }
        }

        var db = settings.Database;
        Check(!string.IsNullOrWhiteSpace(db?.Host), "database.host");
        Check(db is { Port: >= 1 and <= 65535 }, "database.port");
        Check(!string.IsNullOrWhiteSpace(db?.Name), "database.name");
        Check(!string.IsNullOrWhiteSpace(db?.User), "database.user");
        Check(!string.IsNullOrWhiteSpace(db?.PasswordProtected), "database.passwordProtected");

        var sheet = settings.Sheet;
        Check(!string.IsNullOrWhiteSpace(sheet?.SpreadsheetId), "sheet.spreadsheetId");
        Check(!string.IsNullOrWhiteSpace(sheet?.TabName), "sheet.tabName");
        Check(!string.IsNullOrWhiteSpace(sheet?.ServiceAccountKeyPath), "sheet.serviceAccountKeyPath");
        Check(IsKnownZone(sheet?.TimeZone), "sheet.timeZone");
        Check(HasAllHeaders(sheet?.Headers), "sheet.headers");

        Check(IsValidTemplate(settings.FormUrlTemplate), "form.urlTemplate");
        Check(settings.ImportAutoMinutes is 0 or (>= 1 and <= 1440), "import.autoMinutes");
        Check(settings.StaleHours is >= 1 and <= 720, "alerts.staleHours");
        Check(IsKnownZone(settings.DisplayTimeZone), "display.timeZone");

        return issues;
    }

    private static bool HasAllHeaders(SheetHeaderNames? headers) =>
        headers is not null
        && !string.IsNullOrWhiteSpace(headers.Timestamp)
        && !string.IsNullOrWhiteSpace(headers.Vehicle)
        && !string.IsNullOrWhiteSpace(headers.Category)
        && !string.IsNullOrWhiteSpace(headers.Description)
        && !string.IsNullOrWhiteSpace(headers.Urgency)
        && !string.IsNullOrWhiteSpace(headers.Attachment);

    private static bool IsKnownZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
#pragma warning disable CA1031 // Any failure to resolve the id, including a broken zone file, means the zone is unknown.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    private static bool IsValidTemplate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template) || !template.Contains(Placeholder, StringComparison.Ordinal))
        {
            return false;
        }

        var probe = template.Replace(Placeholder, "1", StringComparison.Ordinal);
        return !probe.Any(char.IsWhiteSpace)
            && Uri.TryCreate(probe, UriKind.Absolute, out var uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
    }
}
