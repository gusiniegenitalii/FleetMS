using System.Text.RegularExpressions;

namespace Fleet.Checks;

public sealed record Criterion(string Id, string Slice, int Number, string Text, bool Skipped);

// Reads the acceptance criteria of tech.md (section 15) and finds the ones that no test mentions.
public static class CriteriaCheck
{
    private static readonly Regex SliceHeading = new(@"^###\s+Слайс\s+(?<label>\S+?):", RegexOptions.CultureInvariant);
    private static readonly Regex Item = new(@"^(?<n>\d+)\.\s+(?<text>.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex Skip = new(@"\((?:ручной|CI:[^)]*)\)\.?\s*$", RegexOptions.CultureInvariant);

    public static IReadOnlyList<Criterion> Parse(string techMd)
    {
        ArgumentNullException.ThrowIfNull(techMd);
        var result = new List<Criterion>();
        var inSection = false;
        var inCriteria = false;
        string? label = null;
        foreach (var raw in techMd.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inSection = line.StartsWith("## 15.", StringComparison.Ordinal);
                inCriteria = false;
                continue;
            }

            if (!inSection)
            {
                continue;
            }

            var heading = SliceHeading.Match(line);
            if (heading.Success)
            {
                label = heading.Groups["label"].Value;
                inCriteria = false;
                continue;
            }

            if (line.StartsWith("**", StringComparison.Ordinal))
            {
                inCriteria = line.StartsWith("**Критерии приёмки:**", StringComparison.Ordinal);
                continue;
            }

            if (line.StartsWith("---", StringComparison.Ordinal) || line.StartsWith('#'))
            {
                inCriteria = false;
                continue;
            }

            var item = Item.Match(line);
            if (inCriteria && label is not null && item.Success)
            {
                var number = int.Parse(item.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
                var text = item.Groups["text"].Value;
                result.Add(new Criterion($"S{label}.{number}", label, number, text, Skip.IsMatch(text)));
            }
        }

        return result;
    }

    // Keeps the slices up to and including the named one, in document order. A null label keeps everything.
    public static IReadOnlyList<Criterion> Through(IReadOnlyList<Criterion> all, string? label)
    {
        ArgumentNullException.ThrowIfNull(all);
        if (label is null)
        {
            return all;
        }

        var order = all.Select(c => c.Slice).Distinct(StringComparer.Ordinal).ToList();
        var index = order.FindIndex(s => string.Equals(s, label, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new ArgumentException($"Unknown slice '{label}'.", nameof(label));
        }

        var allowed = order.Take(index + 1).ToHashSet(StringComparer.Ordinal);
        return all.Where(c => allowed.Contains(c.Slice)).ToList();
    }

    // The id may be written S1.2, S1_2 or s1_2 and must not run into a longer number (S1.20).
    public static IReadOnlyList<string> Missing(IReadOnlyList<Criterion> criteria, IEnumerable<string> testTexts)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(testTexts);
        var corpus = string.Join('\n', testTexts);
        return criteria
            .Where(c => !c.Skipped)
            .Where(c => !Regex.IsMatch(
                corpus,
                $@"(?<![A-Za-z0-9])S{Regex.Escape(c.Slice)}[._ ]{c.Number}(?![0-9])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Select(c => c.Id)
            .ToList();
    }
}
