using System.Text;
using Fleet.Core;

namespace Fleet.Tests;

public class CsvWriterTests
{
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("a\nb", "\"a\nb\"")]
    [InlineData("a\r\nb", "\"a\r\nb\"")]
    [InlineData("\u041F\u0440\u0438\u0432\u0435\u0442 \U0001F600", "\u041F\u0440\u0438\u0432\u0435\u0442 \U0001F600")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1", "'+1")]
    [InlineData("-5", "'-5")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tx", "'\tx")]
    [InlineData("\rx", "\"'\rx\"")]
    [InlineData("=a\"b", "\"'=a\"\"b\"")]
    [InlineData("a=b", "a=b")]
    [InlineData(" =1", " =1")]
    public void S7_5_Cells_are_quoted_and_formulas_are_neutralized(string? value, string expected) =>
        Assert.Equal(expected, CsvWriter.Cell(value));

    [Fact]
    public void S7_5_The_file_starts_with_a_byte_order_mark_and_uses_semicolons_and_crlf()
    {
        var bytes = CsvWriter.Write(new IReadOnlyList<string?>[]
        {
            new string?[] { "a", "b;c", null },
            new string?[] { "\u0434\u0430", "=x", string.Empty },
        });

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        Assert.Equal("a;\"b;c\";\r\n\u0434\u0430;'=x;\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    [Fact]
    public void S7_5_No_rows_give_only_the_byte_order_mark()
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, CsvWriter.Write(Array.Empty<IReadOnlyList<string?>>()));
        Assert.Throws<ArgumentNullException>(() => CsvWriter.Write(null!));
    }
}
