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

    [Fact]
    public void S0A_10_NaturalCompare_handles_equal_and_missing_values()
    {
        Assert.Equal(0, Text.NaturalCompare(null, null));
        Assert.Equal(0, Text.NaturalCompare("a1", new string("a1".AsSpan())));
        Assert.True(Text.NaturalCompare("a", null) > 0);
        Assert.True(Text.NaturalCompare(null, "a") < 0);
    }

    [Fact]
    public void S0A_10_NaturalCompare_puts_digits_before_letters_and_shorter_before_longer()
    {
        Assert.True(Text.NaturalCompare("1", "a") < 0);
        Assert.True(Text.NaturalCompare("a", "1") > 0);
        Assert.True(Text.NaturalCompare("ab", "a") > 0);
        Assert.True(Text.NaturalCompare("a", "ab") < 0);
        Assert.True(Text.NaturalCompare("b", "a") > 0);
        Assert.True(Text.NaturalCompare("a2", "a10") < 0);
        Assert.True(Text.NaturalCompare("a10", "a2") > 0);
        Assert.True(Text.NaturalCompare("9", "10") < 0);
        Assert.True(Text.NaturalCompare("A1", "a2") < 0);
    }

    [Fact]
    public void S0A_10_NaturalCompare_orders_equal_values_with_leading_zeros_consistently()
    {
        Assert.True(Text.NaturalCompare("01", "1") != 0);
        Assert.Equal(-Math.Sign(Text.NaturalCompare("01", "1")), Math.Sign(Text.NaturalCompare("1", "01")));
        Assert.Equal(0, Text.NaturalCompare("007", "007"));
    }

    [Fact]
    public void S0A_10_PreviewLine_handles_empty_and_blank_text()
    {
        Assert.Equal(string.Empty, Text.PreviewLine(null, 10));
        Assert.Equal(string.Empty, Text.PreviewLine(string.Empty, 10));
        Assert.Equal(string.Empty, Text.PreviewLine("  \r\n\t ", 10));
        Assert.Equal("abc", Text.PreviewLine("abc", 3));
    }

    [Fact]
    public void S0A_10_PreviewLine_does_not_leave_a_space_before_the_ellipsis()
    {
        Assert.Equal("ab\u2026", Text.PreviewLine("ab cd", 4));
        Assert.Equal("ab \u2026".Replace(" ", string.Empty, StringComparison.Ordinal), Text.PreviewLine("ab  cd", 4));
    }

    [Fact]
    public void S0A_10_Null_arguments_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => Text.Fold(null!));
        Assert.Throws<ArgumentNullException>(() => Text.NormalizePlate(null!));
    }

    [Fact]
    public void S0A_10_NaturalCompare_treats_characters_around_the_digit_range_as_text()
    {
        Assert.True(Text.NaturalCompare("a-1", "a-2") < 0);
        Assert.True(Text.NaturalCompare("a/1", "a:1") < 0);
        Assert.True(Text.NaturalCompare("a:1", "a/1") > 0);
        Assert.True(Text.NaturalCompare("a1", "a-1") != 0);
    }

    [Fact]
    public void S2_1_Fleet_numbers_sort_naturally()
    {
        var items = new List<string> { "31\u0410", "31", "9", "100", "10" };
        items.Sort(Text.NaturalCompare);
        Assert.Equal(new[] { "9", "10", "31", "31\u0410", "100" }, items);
    }

    [Fact]
    public void S2_2_PrepareQuery_trims_folds_and_cuts_to_one_hundred_code_points()
    {
        Assert.Null(Text.PrepareQuery(null));
        Assert.Null(Text.PrepareQuery("   "));
        Assert.Equal("caf\u00E9", Text.PrepareQuery("  CAFE\u0301 "));
        Assert.Equal(100, Text.PrepareQuery(new string('x', 10000))!.Length);
        Assert.Equal(100, Text.PrepareQuery(string.Concat(Enumerable.Repeat("\U0001F600", 200)))!.EnumerateRunes().Count());
        Assert.Equal("ab", Text.PrepareQuery("ab " + new string('x', 5), 3));
        Assert.Equal("%_'", Text.PrepareQuery("%_'"));
        Assert.Equal(Text.PrepareQuery("\u0451"), Text.PrepareQuery("\u0435\u0308"));
    }
}
