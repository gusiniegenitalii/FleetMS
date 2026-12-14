using Fleet.Core;
using Fleet.Sheets;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class GvizTableTests
{
    private static string Body(string table) =>
        "/*O_o*/\ngoogle.visualization.Query.setResponse({\"version\":\"0.6\",\"reqId\":\"0\",\"status\":\"ok\",\"table\":" + table + "});";

    [Fact]
    public void SR_1_The_labels_become_the_header_row_and_the_cells_keep_their_types()
    {
        var body = Body(
            "{\"cols\":[{\"label\":\"Time\",\"type\":\"datetime\"},{\"label\":\"Car\",\"type\":\"string\"},{\"label\":\"Km\",\"type\":\"number\"},"
            + "{\"label\":\"Done\",\"type\":\"boolean\"},{\"label\":\"At\",\"type\":\"timeofday\"},{\"label\":\"Day\",\"type\":\"date\"}],"
            + "\"rows\":[{\"c\":[{\"v\":\"Date(2026,11,14,12,0,0)\"},{\"v\":\"31\"},{\"v\":12.5},{\"v\":true},{\"v\":[6,0,0,0]},{\"v\":\"Date(1899,11,31)\"}]},"
            + "{\"c\":[null,{\"v\":null},{\"v\":1},{\"v\":false},{\"v\":[1]},{\"v\":\"not a date\"}]},"
            + "{\"c\":[{\"v\":\"Date(2026,11,14)\"}]}]}");

        var rows = GvizTable.Parse(body);

        Assert.Equal(4, rows.Count);
        Assert.Equal(new object?[] { "Time", "Car", "Km", "Done", "At", "Day" }, rows[0]);
        Assert.Equal(46370.5, rows[1][0]);
        Assert.Equal("31", rows[1][1]);
        Assert.Equal(12.5, rows[1][2]);
        Assert.Equal("TRUE", rows[1][3]);
        Assert.Equal(0.25, rows[1][4]);
        Assert.Equal(1.0, rows[1][5]);
        Assert.Equal(new object?[] { null, null, 1.0, "FALSE", null, "not a date" }, rows[2]);
        Assert.Equal(new object?[] { 46370.0, null, null, null, null, null }, rows[3]);
    }

    [Fact]
    public void SR_1_A_label_that_is_missing_and_a_value_of_an_unknown_kind_are_empty()
    {
        var rows = GvizTable.Parse(Body("{\"cols\":[{},{\"label\":\"B\",\"type\":\"string\"}],\"rows\":[{\"c\":[{\"v\":{}},{\"v\":\"x\"}]}]}"));

        Assert.Equal(2, rows.Count);
        Assert.Equal(new object?[] { null, "B" }, rows[0]);
        Assert.Equal(new object?[] { null, "x" }, rows[1]);
    }

    [Theory]
    [InlineData("Date(x,1,2)")]
    [InlineData("2026-12-14")]
    [InlineData("Date(2026,11,14")]
    public void SR_1_A_date_that_cannot_be_read_stays_as_text(string text)
    {
        var rows = GvizTable.Parse(Body("{\"cols\":[{\"label\":\"T\",\"type\":\"datetime\"}],\"rows\":[{\"c\":[{\"v\":\"" + text + "\"}]}]}"));

        Assert.Equal(text, rows[1][0]);
    }

    [Theory]
    [InlineData("<html><body>Sign in</body></html>")]
    [InlineData("")]
    [InlineData("setResponse(")]
    public void SR_2_Anything_but_the_data_is_an_access_error(string body)
    {
        var error = Assert.Throws<SheetException>(() => GvizTable.Parse(body));

        Assert.Equal(ErrorCode.SheetAccessDenied, error.Code);
    }

    [Fact]
    public void SR_2_An_access_denied_answer_is_an_access_error_and_other_errors_are_not()
    {
        var denied = "google.visualization.Query.setResponse({\"status\":\"error\",\"errors\":[{\"reason\":\"access_denied\"}]});";
        var other = "google.visualization.Query.setResponse({\"status\":\"error\",\"errors\":[{\"reason\":\"invalid_query\"}]});";
        var bare = "google.visualization.Query.setResponse({\"status\":\"error\"});";
        var empty = "google.visualization.Query.setResponse({});";
        var noTable = "google.visualization.Query.setResponse({\"status\":\"ok\"});";

        Assert.Equal(ErrorCode.SheetAccessDenied, Assert.Throws<SheetException>(() => GvizTable.Parse(denied)).Code);
        Assert.Equal(ErrorCode.SheetUnavailable, Assert.Throws<SheetException>(() => GvizTable.Parse(other)).Code);
        Assert.Equal(ErrorCode.SheetUnavailable, Assert.Throws<SheetException>(() => GvizTable.Parse(bare)).Code);
        Assert.Equal(ErrorCode.SheetUnavailable, Assert.Throws<SheetException>(() => GvizTable.Parse(empty)).Code);
        Assert.Equal(ErrorCode.SheetUnavailable, Assert.Throws<SheetException>(() => GvizTable.Parse(noTable)).Code);
    }

    [Fact]
    public void SR_2_A_broken_answer_is_an_unavailable_table()
    {
        var error = Assert.Throws<SheetException>(() => GvizTable.Parse("google.visualization.Query.setResponse({not json});"));

        Assert.Equal(ErrorCode.SheetUnavailable, error.Code);
    }

    [Fact]
    public async Task SR_3_A_key_file_chooses_the_service_account_and_no_key_chooses_the_link()
    {
        var withKey = new FakeSheetSource { Values = new IReadOnlyList<object?>[] { new object?[] { "key" } } };
        var byLink = new FakeSheetSource { Values = new IReadOnlyList<object?>[] { new object?[] { "link" } } };
        var source = new ChoosingSheetSource(withKey, byLink);
        var sheet = new SheetSettings("id", "tab", string.Empty, "UTC", SheetHeaders.Defaults);

        Assert.Equal("link", (await source.ReadAll(sheet, CancellationToken.None))[0][0]);
        Assert.Equal("link", (await source.ReadAll(sheet with { ServiceAccountKeyPath = " " }, CancellationToken.None))[0][0]);
        Assert.Equal("key", (await source.ReadAll(sheet with { ServiceAccountKeyPath = "key.json" }, CancellationToken.None))[0][0]);
    }
}
