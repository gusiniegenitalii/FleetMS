using Fleet.Core;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class SettingsRulesTests
{
    private static readonly AppSettings Valid = Builders.ValidSettings();

    [Fact]
    public void S0A_13_Valid_settings_have_no_issues() =>
        Assert.Empty(SettingsRules.Validate(Valid));

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void S0A_13_Port_outside_range_is_reported(int port) =>
        AssertSingle("database.port", Valid with { Database = Valid.Database with { Port = port } });

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void S0A_13_Blank_host_is_reported(string host) =>
        AssertSingle("database.host", Valid with { Database = Valid.Database with { Host = host } });

    [Fact]
    public void S0A_13_Unknown_sheet_time_zone_is_reported() =>
        AssertSingle("sheet.timeZone", Valid with { Sheet = Valid.Sheet with { TimeZone = "Mars/Base" } });

    [Fact]
    public void S0A_13_Unknown_display_time_zone_is_reported() =>
        AssertSingle("display.timeZone", Valid with { DisplayTimeZone = "Mars/Base" });

    [Fact]
    public void S0A_13_Blank_header_name_is_reported() =>
        AssertSingle("sheet.headers", Valid with { Sheet = Valid.Sheet with { Headers = Valid.Sheet.Headers with { Urgency = " " } } });

    [Theory]
    [InlineData("https://forms.example/x")]
    [InlineData("http://forms.example/x?f={fleetNumber}")]
    [InlineData("")]
    public void S0A_13_Bad_form_template_is_reported(string template) =>
        AssertSingle("form.urlTemplate", Valid with { FormUrlTemplate = template });

    [Theory]
    [InlineData(-1)]
    [InlineData(1441)]
    public void S0A_13_Auto_import_outside_range_is_reported(int minutes) =>
        AssertSingle("import.autoMinutes", Valid with { ImportAutoMinutes = minutes });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1440)]
    public void S0A_13_Auto_import_boundaries_are_valid(int minutes) =>
        Assert.Empty(SettingsRules.Validate(Valid with { ImportAutoMinutes = minutes }));

    [Theory]
    [InlineData(0)]
    [InlineData(721)]
    public void S0A_13_Stale_hours_outside_range_are_reported(int hours) =>
        AssertSingle("alerts.staleHours", Valid with { StaleHours = hours });

    [Theory]
    [InlineData(1)]
    [InlineData(720)]
    public void S0A_13_Stale_hours_boundaries_are_valid(int hours) =>
        Assert.Empty(SettingsRules.Validate(Valid with { StaleHours = hours }));

    [Fact]
    public void S0A_13_All_issues_are_returned_at_once_in_table_order()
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

    [Fact]
    public void S0A_13_Missing_sections_are_reported_instead_of_throwing()
    {
        var issues = SettingsRules.Validate(Valid with { Database = null!, Sheet = null!, FormUrlTemplate = null! });

        var fields = issues.Select(i => i.Field).ToList();
        Assert.Contains("database.host", fields);
        Assert.Contains("database.port", fields);
        Assert.Contains("database.passwordProtected", fields);
        Assert.Contains("sheet.spreadsheetId", fields);
        Assert.Contains("sheet.timeZone", fields);
        Assert.Contains("sheet.headers", fields);
        Assert.Contains("form.urlTemplate", fields);
    }

    [Fact]
    public void S0A_13_Null_headers_and_blank_sheet_fields_are_reported()
    {
        Assert.Equal("sheet.headers", Assert.Single(SettingsRules.Validate(Valid with { Sheet = Valid.Sheet with { Headers = null! } })).Field);
        foreach (var header in new Func<SheetHeaderNames, SheetHeaderNames>[]
        {
            h => h with { Timestamp = " " },
            h => h with { Vehicle = string.Empty },
            h => h with { Category = " " },
            h => h with { Description = string.Empty },
        })
        {
            Assert.Equal("sheet.headers", Assert.Single(SettingsRules.Validate(Valid with { Sheet = Valid.Sheet with { Headers = header(Valid.Sheet.Headers) } })).Field);
        }

        Assert.Equal("sheet.tabName", Assert.Single(SettingsRules.Validate(Valid with { Sheet = Valid.Sheet with { TabName = " " } })).Field);
        Assert.Equal("sheet.serviceAccountKeyPath", Assert.Single(SettingsRules.Validate(Valid with { Sheet = Valid.Sheet with { ServiceAccountKeyPath = string.Empty } })).Field);
        Assert.Equal("sheet.spreadsheetId", Assert.Single(SettingsRules.Validate(Valid with { Sheet = Valid.Sheet with { SpreadsheetId = string.Empty } })).Field);
        Assert.Equal("database.name", Assert.Single(SettingsRules.Validate(Valid with { Database = Valid.Database with { Name = " " } })).Field);
        Assert.Equal("database.user", Assert.Single(SettingsRules.Validate(Valid with { Database = Valid.Database with { User = " " } })).Field);
        Assert.Equal("database.passwordProtected", Assert.Single(SettingsRules.Validate(Valid with { Database = Valid.Database with { PasswordProtected = string.Empty } })).Field);
    }

    [Fact]
    public void S0A_13_Templates_with_whitespace_or_without_a_scheme_are_reported()
    {
        AssertSingle("form.urlTemplate", Valid with { FormUrlTemplate = "https://forms.example/a b?f={fleetNumber}" });
        AssertSingle("form.urlTemplate", Valid with { FormUrlTemplate = "not a url {fleetNumber}" });
        AssertSingle("sheet.timeZone", Valid with { Sheet = Valid.Sheet with { TimeZone = " " } });
        AssertSingle("display.timeZone", Valid with { DisplayTimeZone = null! });
        Assert.Throws<ArgumentNullException>(() => SettingsRules.Validate(null!));
    }

    private static void AssertSingle(string field, AppSettings settings)
    {
        var issue = Assert.Single(SettingsRules.Validate(settings));
        Assert.Equal(field, issue.Field);
        Assert.Equal(ErrorCode.SettingsInvalid, issue.Code);
    }
}
