using Fleet.Core;

namespace Fleet.Tests;

public class SettingsRulesTests
{
    private static readonly AppSettings Valid = new(
        new DatabaseSettings("db.local", 5432, "fleet", "fleet_user", "QUJD"),
        new SheetSettings("sheet-id", "tab", "key.json", "Asia/Novokuznetsk",
            new SheetHeaderNames("timestamp", "vehicle", "category", "description", "urgency", "attachment")),
        "https://forms.example/x?fleet={fleetNumber}",
        5,
        4,
        "Asia/Novokuznetsk");

    [Fact]
    public void Valid_settings_have_no_issues() =>
        Assert.Empty(SettingsRules.Validate(Valid));

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void Port_outside_range_is_reported(int port) =>
        AssertSingle("database.port", Valid with { Database = Valid.Database with { Port = port } });

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Blank_host_is_reported(string host) =>
        AssertSingle("database.host", Valid with { Database = Valid.Database with { Host = host } });

    [Fact]
    public void Unknown_sheet_time_zone_is_reported() =>
        AssertSingle("sheet.timeZone", Valid with { Sheet = Valid.Sheet with { TimeZone = "Mars/Base" } });

    [Fact]
    public void Unknown_display_time_zone_is_reported() =>
        AssertSingle("display.timeZone", Valid with { DisplayTimeZone = "Mars/Base" });

    [Fact]
    public void Blank_header_name_is_reported() =>
        AssertSingle("sheet.headers", Valid with { Sheet = Valid.Sheet with { Headers = Valid.Sheet.Headers with { Urgency = " " } } });

    [Theory]
    [InlineData("https://forms.example/x")]
    [InlineData("http://forms.example/x?f={fleetNumber}")]
    [InlineData("")]
    public void Bad_form_template_is_reported(string template) =>
        AssertSingle("form.urlTemplate", Valid with { FormUrlTemplate = template });

    [Theory]
    [InlineData(-1)]
    [InlineData(1441)]
    public void Auto_import_outside_range_is_reported(int minutes) =>
        AssertSingle("import.autoMinutes", Valid with { ImportAutoMinutes = minutes });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1440)]
    public void Auto_import_boundaries_are_valid(int minutes) =>
        Assert.Empty(SettingsRules.Validate(Valid with { ImportAutoMinutes = minutes }));

    [Theory]
    [InlineData(0)]
    [InlineData(721)]
    public void Stale_hours_outside_range_are_reported(int hours) =>
        AssertSingle("alerts.staleHours", Valid with { StaleHours = hours });

    [Theory]
    [InlineData(1)]
    [InlineData(720)]
    public void Stale_hours_boundaries_are_valid(int hours) =>
        Assert.Empty(SettingsRules.Validate(Valid with { StaleHours = hours }));

    [Fact]
    public void All_issues_are_returned_at_once_in_table_order()
    {
        var settings = Valid with
        {
            Database = Valid.Database with { Host = " " },
            StaleHours = 0,
            DisplayTimeZone = string.Empty,
        };

        var issues = SettingsRules.Validate(settings);

        Assert.Equal(new[] { "database.host", "alerts.staleHours", "display.timeZone" }, issues.Select(i => i.Field));
        Assert.All(issues, i => Assert.Equal(ErrorCode.SettingsInvalid, i.Code));
    }

    private static void AssertSingle(string field, AppSettings settings)
    {
        var issue = Assert.Single(SettingsRules.Validate(settings));
        Assert.Equal(field, issue.Field);
        Assert.Equal(ErrorCode.SettingsInvalid, issue.Code);
    }
}
