using System.Text.Json;
using Fleet.Core;
using Fleet.Presentation;

namespace Fleet.App.Services;

// File shape of settings.json (tech.md, section 2). Missing values stay null and fail SettingsRules later.
public sealed class SettingsDto
{
    public DatabaseDto? Database { get; set; }

    public SheetDto? Sheet { get; set; }

    public FormDto? Form { get; set; }

    public ImportDto? Import { get; set; }

    public AlertsDto? Alerts { get; set; }

    public DisplayDto? Display { get; set; }
}

public sealed class DatabaseDto
{
    public string? Host { get; set; }

    public int? Port { get; set; }

    public string? Name { get; set; }

    public string? User { get; set; }

    public string? PasswordProtected { get; set; }
}

public sealed class SheetDto
{
    public string? SpreadsheetId { get; set; }

    public string? TabName { get; set; }

    public string? ServiceAccountKeyPath { get; set; }

    public string? TimeZone { get; set; }

    public HeadersDto? Headers { get; set; }
}

public sealed class HeadersDto
{
    public string? Timestamp { get; set; }

    public string? Vehicle { get; set; }

    public string? Category { get; set; }

    public string? Description { get; set; }

    public string? Urgency { get; set; }

    public string? Attachment { get; set; }
}

public sealed class FormDto
{
    public string? UrlTemplate { get; set; }
}

public sealed class ImportDto
{
    public int? AutoMinutes { get; set; }
}

public sealed class AlertsDto
{
    public int? StaleHours { get; set; }
}

public sealed class DisplayDto
{
    public string? TimeZone { get; set; }
}

public sealed class JsonSettingsStore(ISecretProtector protector, string? path = null) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _path = path ?? DefaultPath();

    // %APPDATA%\Fleet\settings.json unless FLEET_SETTINGS_PATH names another file.
    public static string DefaultPath()
    {
        var custom = Environment.GetEnvironmentVariable("FLEET_SETTINGS_PATH");
        return string.IsNullOrWhiteSpace(custom)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Fleet", "settings.json")
            : custom;
    }

    public SettingsLoad Load()
    {
        if (!File.Exists(_path))
        {
            return new SettingsLoad(SettingsLoadStatus.Missing, null);
        }

        try
        {
            var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(_path), Options)
                ?? throw new JsonException("The settings file is empty.");
            return new SettingsLoad(SettingsLoadStatus.Ok, ToSettings(dto));
        }
        catch (JsonException)
        {
            File.Move(_path, _path + ".bad", overwrite: true);
            return new SettingsLoad(SettingsLoadStatus.Corrupt, null);
        }
    }

    public void Save(AppSettings settings, string databasePassword)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(databasePassword);
        var directory = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(ToDto(settings, protector.Protect(databasePassword)), Options);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, _path, overwrite: true);
    }

    // A value missing from the file takes its default from tech.md, section 2; required values stay empty
    // and are reported by SettingsRules.
    private static AppSettings ToSettings(SettingsDto dto)
    {
        var sheetZone = dto.Sheet?.TimeZone ?? string.Empty;
        var headers = dto.Sheet?.Headers;
        return new AppSettings(
            new DatabaseSettings(
                dto.Database?.Host ?? string.Empty,
                dto.Database?.Port ?? 5432,
                dto.Database?.Name ?? string.Empty,
                dto.Database?.User ?? string.Empty,
                dto.Database?.PasswordProtected ?? string.Empty),
            new SheetSettings(
                dto.Sheet?.SpreadsheetId ?? string.Empty,
                dto.Sheet?.TabName ?? SheetHeaders.DefaultTabName,
                dto.Sheet?.ServiceAccountKeyPath ?? string.Empty,
                sheetZone,
                new SheetHeaderNames(
                    headers?.Timestamp ?? SheetHeaders.Defaults.Timestamp,
                    headers?.Vehicle ?? SheetHeaders.Defaults.Vehicle,
                    headers?.Category ?? SheetHeaders.Defaults.Category,
                    headers?.Description ?? SheetHeaders.Defaults.Description,
                    headers?.Urgency ?? SheetHeaders.Defaults.Urgency,
                    headers?.Attachment ?? SheetHeaders.Defaults.Attachment)),
            dto.Form?.UrlTemplate ?? string.Empty,
            dto.Import?.AutoMinutes ?? 5,
            dto.Alerts?.StaleHours ?? 4,
            dto.Display?.TimeZone ?? sheetZone);
    }

    private static SettingsDto ToDto(AppSettings s, string passwordProtected) => new()
    {
        Database = new DatabaseDto
        {
            Host = s.Database.Host,
            Port = s.Database.Port,
            Name = s.Database.Name,
            User = s.Database.User,
            PasswordProtected = passwordProtected,
        },
        Sheet = new SheetDto
        {
            SpreadsheetId = s.Sheet.SpreadsheetId,
            TabName = s.Sheet.TabName,
            ServiceAccountKeyPath = s.Sheet.ServiceAccountKeyPath,
            TimeZone = s.Sheet.TimeZone,
            Headers = new HeadersDto
            {
                Timestamp = s.Sheet.Headers.Timestamp,
                Vehicle = s.Sheet.Headers.Vehicle,
                Category = s.Sheet.Headers.Category,
                Description = s.Sheet.Headers.Description,
                Urgency = s.Sheet.Headers.Urgency,
                Attachment = s.Sheet.Headers.Attachment,
            },
        },
        Form = new FormDto { UrlTemplate = s.FormUrlTemplate },
        Import = new ImportDto { AutoMinutes = s.ImportAutoMinutes },
        Alerts = new AlertsDto { StaleHours = s.StaleHours },
        Display = new DisplayDto { TimeZone = s.DisplayTimeZone },
    };
}
