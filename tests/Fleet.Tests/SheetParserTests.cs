using Fleet.Core;
using Fleet.Sheets;

namespace Fleet.Tests;

public class SheetParserTests
{
    private static readonly SheetHeaderNames Names = new("time", "car", "kind", "text", "urgency", "file");

    private static object?[] Row(params object?[] cells) => cells;

    private static IReadOnlyList<object?>[] Sheet(params IReadOnlyList<object?>[] rows) => rows;

    [Fact]
    public void S3_1_Columns_are_found_by_title_in_any_order()
    {
        var sheet = Sheet(
            Row("file", "urgency", "text", "kind", "car", "time"),
            Row("https://example.com/a", "high", "No brakes", "Brakes", "31", 45000.5));

        var result = SheetParser.Parse(sheet, Names);

        Assert.True(result.IsOk);
        var row = Assert.Single(result.Value!);
        Assert.Equal(new SheetRow(2, 45000.5, "31", "Brakes", "No brakes", "high", "https://example.com/a"), row);
    }

    [Fact]
    public void S3_1_Titles_ignore_case_and_spaces_at_the_ends()
    {
        var sheet = Sheet(
            Row("  TIME ", "Car", " kind", "TEXT  ", "Urgency", "File"),
            Row(1.0, "31", "Brakes", "x", "low", null));

        var result = SheetParser.Parse(sheet, Names);

        Assert.True(result.IsOk);
        Assert.Equal("31", Assert.Single(result.Value!).Vehicle);
    }

    [Fact]
    public void S3_1_Extra_columns_are_ignored()
    {
        var sheet = Sheet(
            Row("note", "time", "car", "kind", "text", "urgency", "other"),
            Row("ignore me", 5.0, "31", "Brakes", "x", "low", "also"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.True(result.IsOk);
        Assert.Equal(new SheetRow(2, 5.0, "31", "Brakes", "x", "low", null), Assert.Single(result.Value!));
    }

    [Theory]
    [InlineData("time")]
    [InlineData("car")]
    [InlineData("kind")]
    [InlineData("text")]
    [InlineData("urgency")]
    public void S3_1_A_missing_required_title_is_sheet_headers_invalid_and_gives_no_rows(string missing)
    {
        var titles = new[] { "time", "car", "kind", "text", "urgency", "file" }.Where(t => t != missing).Cast<object?>().ToArray();
        var sheet = Sheet(Row(titles), Row(titles.Select(_ => (object?)"v").ToArray()));

        var result = SheetParser.Parse(sheet, Names);

        Assert.Equal(ErrorCode.SheetHeadersInvalid, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public void S3_1_An_empty_sheet_is_sheet_headers_invalid()
    {
        var result = SheetParser.Parse(Sheet(), Names);

        Assert.Equal(ErrorCode.SheetHeadersInvalid, result.Error);
    }

    [Fact]
    public void S3_1_The_attachment_column_is_optional()
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency"),
            Row(1.0, "31", "Brakes", "x", "low"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.True(result.IsOk);
        Assert.Null(Assert.Single(result.Value!).AttachmentUrl);
    }

    [Fact]
    public void S3_1_Empty_rows_are_skipped_and_the_other_rows_keep_their_sheet_numbers()
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency", "file"),
            Row(1.0, "31", "Brakes", "x", "low"),
            Row(),
            Row(null, "  ", string.Empty),
            Row(2.0, "32", "Brakes", "y", "low"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.True(result.IsOk);
        Assert.Equal(new[] { 2, 5 }, result.Value!.Select(r => r.RowNumber).ToArray());
    }

    [Fact]
    public void S3_1_A_row_shorter_than_the_titles_gets_empty_cells()
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency", "file"),
            Row(1.0, "31"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.Equal(new SheetRow(2, 1.0, "31", null, null, null, null), Assert.Single(result.Value!));
    }

    [Theory]
    [InlineData(31.0)]
    [InlineData(31L)]
    [InlineData(31)]
    [InlineData("31")]
    public void S3_1_The_number_31_and_31_point_0_become_the_text_31(object cell)
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency", "file"),
            Row(1.0, cell, "Brakes", "x", "low"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.Equal("31", Assert.Single(result.Value!).Vehicle);
    }

    [Fact]
    public void S3_1_A_text_in_the_time_column_gives_no_serial()
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency", "file"),
            Row("yesterday", "31", "Brakes", "x", "low"));

        var result = SheetParser.Parse(sheet, Names);

        Assert.Null(Assert.Single(result.Value!).TimestampSerial);
    }

    [Fact]
    public void S3_1_The_default_titles_of_the_form_are_found()
    {
        var h = SheetHeaders.Defaults;
        var sheet = Sheet(
            Row(h.Timestamp, h.Vehicle, h.Category, h.Description, h.Urgency, h.Attachment),
            Row(46000.25, 31.0, "Brakes", "x", "Низкая", null));

        var result = SheetParser.Parse(sheet, h);

        Assert.True(result.IsOk);
        Assert.Equal("31", Assert.Single(result.Value!).Vehicle);
    }

    [Fact]
    public void S3_1_Numbers_of_any_kind_are_read_as_the_time_serial()
    {
        foreach (var cell in new object[] { 2.5, 2.5f, 2.5m, 2L, 2, (short)2, (byte)2 })
        {
            var sheet = Sheet(
                Row("time", "car", "kind", "text", "urgency", "file"),
                Row(cell, "31", "Brakes", "x", "low"));

            var result = SheetParser.Parse(sheet, Names);

            Assert.Equal(Convert.ToDouble(cell, System.Globalization.CultureInfo.InvariantCulture), Assert.Single(result.Value!).TimestampSerial);
        }
    }

    [Fact]
    public void S3_1_Numbers_and_other_values_in_a_text_column_become_text()
    {
        var sheet = Sheet(
            Row("time", "car", "kind", "text", "urgency", "file", null),
            Row(1.0, 31.9m, 31.9f, true, 7L, null, "x"));

        var result = SheetParser.Parse(sheet, Names);

        var row = Assert.Single(result.Value!);
        Assert.Equal("31", row.Vehicle);
        Assert.Equal("31", row.Category);
        Assert.Equal("True", row.Description);
        Assert.Equal("7", row.Urgency);
    }
}
