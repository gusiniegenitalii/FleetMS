using System.Globalization;
using Fleet.Core;

namespace Fleet.Tests;

public class TextTests
{
    [Theory]
    [InlineData("AbC")]
    [InlineData("\u0130")]
    [InlineData("\u1E9E")]
    [InlineData("e\u0301X")]
    [InlineData("")]
    public void S0A_10_Fold_is_idempotent(string input) =>
        Assert.Equal(Text.Fold(input), Text.Fold(Text.Fold(input)));

    [Theory]
    [InlineData("\u00E9", "e\u0301")]
    [InlineData("\u0439", "\u0438\u0306")]
    public void S0A_10_Fold_is_equal_for_nfc_and_nfd(string composed, string decomposed) =>
        Assert.Equal(Text.Fold(composed), Text.Fold(decomposed));

    [Fact]
    public void S0A_10_Fold_ignores_process_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("title", Text.Fold("TITLE"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("\u0430 412 \u0432\u043A 142", "\u0410412\u0412\u041A142")]
    [InlineData(" a 412\tbk 142 ", "A412BK142")]
    public void S0A_10_NormalizePlate_removes_spaces_and_uppercases(string input, string expected) =>
        Assert.Equal(expected, Text.NormalizePlate(input));

    [Fact]
    public void S0A_10_NormalizePlate_is_idempotent()
    {
        var once = Text.NormalizePlate("\u0430 412 \u0432\u043A 142");
        Assert.Equal(once, Text.NormalizePlate(once));
    }

    [Fact]
    public void S0A_10_NaturalCompare_orders_numbers_by_value()
    {
        var items = new List<string> { "31\u0410", "9", "31", "10", "2" };
        items.Sort(Text.NaturalCompare);
        Assert.Equal(new[] { "2", "9", "10", "31", "31\u0410" }, items);
    }

    [Fact]
    public void S0A_10_NaturalCompare_is_antisymmetric_with_leading_zeros()
    {
        var forward = Text.NaturalCompare("01", "1");
        Assert.NotEqual(0, forward);
        Assert.Equal(-forward, Text.NaturalCompare("1", "01"));
    }

    [Fact]
    public void S0A_10_NaturalCompare_puts_null_first() =>
        Assert.True(Text.NaturalCompare(null, "a") < 0);

    [Theory]
    [InlineData("a\r\n\tb", 10, "a b")]
    [InlineData("abc", 1, "\u2026")]
    [InlineData("x", 0, "")]
    public void S0A_10_PreviewLine_collapses_whitespace_and_respects_limit(string input, int max, string expected) =>
        Assert.Equal(expected, Text.PreviewLine(input, max));

    [Fact]
    public void S0A_10_PreviewLine_counts_code_points_not_utf16_units()
    {
        var emojis = string.Concat(Enumerable.Repeat("\U0001F600", 10));
        var preview = Text.PreviewLine(emojis, 5);
        Assert.Equal(5, preview.EnumerateRunes().Count());
        Assert.DoesNotContain('\n', preview);
    }
}
