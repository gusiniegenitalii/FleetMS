using System.Text;

namespace Fleet.Core;

public static class Text
{
    // Invariant lowering keeps the result independent of the process culture (tr-TR maps I to a dotless i otherwise).
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Normalize(NormalizationForm.FormC);
    }

    public static string NormalizePlate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormC))
        {
            if (!char.IsWhiteSpace(ch))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString().ToUpperInvariant().Normalize(NormalizationForm.FormC);
    }

    // The text a search compares with: trimmed, cut to max code points and folded; null when nothing is left to search for.
    public static string? PrepareQuery(string? query, int max = 100)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var builder = new StringBuilder();
        var count = 0;
        foreach (var rune in query.Trim().EnumerateRunes())
        {
            if (count == max)
            {
                break;
            }

            builder.Append(rune.ToString());
            count++;
        }

        return Fold(builder.ToString().Trim());
    }

    // Digit runs compare by value, other runs compare ordinally on folded text.
    // The final ordinal comparison of the originals keeps the order total (for example "01" and "1").
    public static int NaturalCompare(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        var a = Fold(left);
        var b = Fold(right);
        var i = 0;
        var j = 0;
        while (i < a.Length && j < b.Length)
        {
            var aDigit = IsAsciiDigit(a[i]);
            var bDigit = IsAsciiDigit(b[j]);
            if (aDigit != bDigit)
            {
                return aDigit ? -1 : 1;
            }

            var startA = i;
            var startB = j;
            while (i < a.Length && IsAsciiDigit(a[i]) == aDigit)
            {
                i++;
            }

            while (j < b.Length && IsAsciiDigit(b[j]) == bDigit)
            {
                j++;
            }

            var runA = a.AsSpan(startA, i - startA);
            var runB = b.AsSpan(startB, j - startB);
            int order;
            if (aDigit)
            {
                runA = runA.TrimStart('0');
                runB = runB.TrimStart('0');
                order = runA.Length != runB.Length
                    ? runA.Length.CompareTo(runB.Length)
                    : runA.SequenceCompareTo(runB);
            }
            else
            {
                order = runA.SequenceCompareTo(runB);
            }

            if (order != 0)
            {
                return Math.Sign(order);
            }
        }

        if (i < a.Length)
        {
            return 1;
        }

        if (j < b.Length)
        {
            return -1;
        }

        return Math.Sign(string.CompareOrdinal(left, right));
    }

    // Collapses every whitespace and control run into one space and cuts the text to max code points,
    // ending with an ellipsis when it was cut.
    public static string PreviewLine(string? text, int max)
    {
        if (max <= 0 || string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var runes = new List<Rune>(text.Length);
        var pendingSpace = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                pendingSpace = runes.Count > 0;
                continue;
            }

            if (pendingSpace)
            {
                runes.Add(new Rune(' '));
                pendingSpace = false;
            }

            runes.Add(rune);
        }

        var builder = new StringBuilder();
        if (runes.Count <= max)
        {
            foreach (var rune in runes)
            {
                builder.Append(rune.ToString());
            }

            return builder.ToString();
        }

        var keep = max - 1;
        while (keep > 0 && runes[keep - 1] == new Rune(' '))
        {
            keep--;
        }

        for (var k = 0; k < keep; k++)
        {
            builder.Append(runes[k].ToString());
        }

        builder.Append('\u2026');
        return builder.ToString();
    }

    private static bool IsAsciiDigit(char ch) => ch is >= '0' and <= '9';
}
