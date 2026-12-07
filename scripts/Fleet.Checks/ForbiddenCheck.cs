using System.Text.RegularExpressions;

namespace Fleet.Checks;

public sealed record Finding(string Path, int Line, string Rule);

// Finds leftovers that must not reach the repository. The words are assembled from parts
// so that this file does not report itself.
public static class ForbiddenCheck
{
    private static readonly (string Rule, Regex Pattern)[] Rules =
    {
        ("TO" + "DO", new Regex(@"\bTO" + @"DO\b", RegexOptions.CultureInvariant)),
        ("FIX" + "ME", new Regex(@"\bFIX" + @"ME\b", RegexOptions.CultureInvariant)),
        ("NotImplemented" + "Exception", new Regex("NotImplemented" + "Exception", RegexOptions.CultureInvariant)),
        ("not " + "implemented", new Regex("not " + "implemented", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("не " + "реализовано", new Regex("не " + "реализовано", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
    };

    public static IReadOnlyList<Finding> Scan(IEnumerable<(string Path, string Text)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var findings = new List<Finding>();
        foreach (var (path, text) in files)
        {
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (rule, pattern) in Rules)
                {
                    if (pattern.IsMatch(lines[i]))
                    {
                        findings.Add(new Finding(path, i + 1, rule));
                    }
                }
            }
        }

        return findings;
    }
}
