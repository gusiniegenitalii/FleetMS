using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace Fleet.Checks;

public sealed record Threshold(int Lines, int Branches, int Functions);

public sealed record CoverageConfig(Threshold Default, IReadOnlyDictionary<string, Threshold> Packages, IReadOnlyList<string> Skip)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static CoverageConfig Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var raw = JsonSerializer.Deserialize<RawConfig>(json, JsonOptions) ?? throw new JsonException("The coverage config is empty.");
        return new CoverageConfig(
            raw.Default ?? throw new JsonException("The coverage config has no default."),
            raw.Packages ?? new Dictionary<string, Threshold>(),
            raw.Skip ?? new List<string>());
    }

    public sealed class RawConfig
    {
        public Threshold? Default { get; set; }

        public Dictionary<string, Threshold>? Packages { get; set; }

        public List<string>? Skip { get; set; }
    }
}

public static class CoverageCheck
{
    // Reads a Cobertura report and returns one message per violated threshold.
    public static IReadOnlyList<string> Check(string coberturaXml, CoverageConfig config)
    {
        ArgumentNullException.ThrowIfNull(coberturaXml);
        ArgumentNullException.ThrowIfNull(config);
        var errors = new List<string>();
        var document = XDocument.Parse(coberturaXml);
        foreach (var package in document.Descendants("package"))
        {
            var name = (string?)package.Attribute("name") ?? string.Empty;
            if (config.Skip.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var threshold = config.Packages.TryGetValue(name, out var own) ? own : config.Default;
            var (lineHit, lineTotal, branchHit, branchTotal, functionHit, functionTotal) = Measure(package);
            Compare(errors, name, "lines", lineHit, lineTotal, threshold.Lines);
            Compare(errors, name, "branches", branchHit, branchTotal, threshold.Branches);
            Compare(errors, name, "functions", functionHit, functionTotal, threshold.Functions);
        }

        return errors;
    }

    // Where the gaps are: uncovered lines and lines whose branches are only partly taken, per source file.
    public static IReadOnlyList<string> Uncovered(string coberturaXml, IReadOnlyCollection<string> packages)
    {
        ArgumentNullException.ThrowIfNull(coberturaXml);
        ArgumentNullException.ThrowIfNull(packages);
        var result = new List<string>();
        foreach (var package in XDocument.Parse(coberturaXml).Descendants("package"))
        {
            var name = (string?)package.Attribute("name") ?? string.Empty;
            if (!packages.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var byFile = package.Descendants("class")
                .GroupBy(c => (string?)c.Attribute("filename") ?? "?", StringComparer.Ordinal);
            foreach (var file in byFile)
            {
                var lines = file.SelectMany(c => c.Elements("lines").Elements("line")).ToList();
                var missed = lines.Where(l => Hits(l) == 0).Select(l => int.Parse((string)l.Attribute("number")!, CultureInfo.InvariantCulture)).Distinct().Order().ToList();
                var partial = lines
                    .Where(l => Hits(l) > 0 && string.Equals((string?)l.Attribute("branch"), "True", StringComparison.OrdinalIgnoreCase)
                        && !((string?)l.Attribute("condition-coverage") ?? string.Empty).StartsWith("100%", StringComparison.Ordinal))
                    .Select(l => int.Parse((string)l.Attribute("number")!, CultureInfo.InvariantCulture)).Distinct().Order().ToList();
                if (missed.Count > 0 || partial.Count > 0)
                {
                    var path = Path.GetFileName(file.Key.Replace('\\', '/'));
                    result.Add($"uncovered {name} {path}: lines {string.Join(',', missed)}; partial branches {string.Join(',', partial)}");
                }
            }
        }

        return result;
    }

    private static void Compare(List<string> errors, string package, string kind, int hit, int total, int percent)
    {
        // Integer arithmetic keeps 99 of 100 lines below a 100 percent threshold.
        if (total > 0 && hit * 100 < percent * total)
        {
            var actual = (double)hit * 100 / total;
            errors.Add(string.Create(CultureInfo.InvariantCulture, $"{package}: {kind} {actual:0.##}% is below {percent}% ({hit}/{total})."));
        }
    }

    private static (int LineHit, int LineTotal, int BranchHit, int BranchTotal, int FunctionHit, int FunctionTotal) Measure(XElement package)
    {
        int lineHit = 0, lineTotal = 0, branchHit = 0, branchTotal = 0, functionHit = 0, functionTotal = 0;
        foreach (var type in package.Descendants("class"))
        {
            foreach (var line in type.Elements("lines").Elements("line"))
            {
                lineTotal++;
                if (Hits(line) > 0)
                {
                    lineHit++;
                }

                var condition = (string?)line.Attribute("condition-coverage");
                if (string.Equals((string?)line.Attribute("branch"), "True", StringComparison.OrdinalIgnoreCase) && condition is not null)
                {
                    var open = condition.IndexOf('(', StringComparison.Ordinal);
                    var slash = condition.IndexOf('/', StringComparison.Ordinal);
                    var close = condition.IndexOf(')', StringComparison.Ordinal);
                    branchHit += int.Parse(condition[(open + 1)..slash], CultureInfo.InvariantCulture);
                    branchTotal += int.Parse(condition[(slash + 1)..close], CultureInfo.InvariantCulture);
                }
            }

            foreach (var method in type.Elements("methods").Elements("method"))
            {
                var lines = method.Elements("lines").Elements("line").ToList();
                if (lines.Count == 0)
                {
                    continue;
                }

                functionTotal++;
                if (lines.Any(l => Hits(l) > 0))
                {
                    functionHit++;
                }
            }
        }

        return (lineHit, lineTotal, branchHit, branchTotal, functionHit, functionTotal);
    }

    private static int Hits(XElement line) => int.Parse((string?)line.Attribute("hits") ?? "0", CultureInfo.InvariantCulture);
}
