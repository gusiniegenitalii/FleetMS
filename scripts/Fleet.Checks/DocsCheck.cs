using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Fleet.Checks;

public static class DocsCheck
{
    // A template line that must be removed once the spec is filled in.
    public const string TemplateMarker = "<!-- fleet:template-placeholder -->";

    public static readonly IReadOnlyList<string> TranslatedDocuments = new[] { "README", "CONTRIBUTING", "SECURITY", "CHANGELOG" };

    private static readonly Regex ModeLine = new(@"^\*\*Локализация:\s*(?<mode>.+?)\*\*\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex SourceLine = new(@"^<!-- i18n-source: (?<name>\S+) sha256:(?<hash>[0-9a-f]{12}) -->$", RegexOptions.CultureInvariant);

    // readFile returns the text of a repository file or null when it is missing.
    public static IReadOnlyList<string> Check(string techMd, Func<string, string?> readFile, IReadOnlyList<string>? requiredSources = null)
    {
        ArgumentNullException.ThrowIfNull(techMd);
        ArgumentNullException.ThrowIfNull(readFile);
        var errors = new List<string>();

        if (techMd.Contains("{{", StringComparison.Ordinal))
        {
            errors.Add("tech.md still holds an unfilled placeholder.");
        }

        if (techMd.Contains(TemplateMarker, StringComparison.Ordinal))
        {
            errors.Add("tech.md still holds the template marker line.");
        }

        var mode = ModeLine.Match(techMd);
        var localized = false;
        if (!mode.Success)
        {
            errors.Add("tech.md has no localization line in its header.");
        }
        else if (mode.Groups["mode"].Value == "включена")
        {
            localized = true;
        }
        else if (mode.Groups["mode"].Value != "отложена")
        {
            errors.Add($"Unknown localization mode '{mode.Groups["mode"].Value}'.");
        }

        foreach (var source in requiredSources ?? Array.Empty<string>())
        {
            if (readFile(source) is null)
            {
                errors.Add($"{source} is missing.");
            }
        }

        if (localized)
        {
            foreach (var name in TranslatedDocuments)
            {
                CheckTranslation(name, readFile, errors);
            }
        }

        return errors;
    }

    public static string SourceHash(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(source.Replace("\r\n", "\n", StringComparison.Ordinal)));
        return Convert.ToHexStringLower(bytes)[..12];
    }

    private static void CheckTranslation(string name, Func<string, string?> readFile, List<string> errors)
    {
        var source = readFile($"{name}.md");
        if (source is null)
        {
            return;
        }

        var translation = readFile($"{name}.ru.md");
        if (translation is null)
        {
            errors.Add($"{name}.ru.md is missing.");
            return;
        }

        var first = translation.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')[0].TrimEnd();
        var header = SourceLine.Match(first);
        if (!header.Success || !string.Equals(header.Groups["name"].Value, $"{name}.md", StringComparison.Ordinal))
        {
            errors.Add($"{name}.ru.md has no i18n-source header on the first line.");
        }
        else if (!string.Equals(header.Groups["hash"].Value, SourceHash(source), StringComparison.Ordinal))
        {
            errors.Add($"{name}.ru.md is stale: the source hash differs.");
        }

        var (sourceHeadings, sourceBlocks) = Structure(source);
        var (translationHeadings, translationBlocks) = Structure(translation);
        if (!sourceHeadings.SequenceEqual(translationHeadings))
        {
            errors.Add($"{name}.ru.md has a different heading structure.");
        }

        if (sourceBlocks != translationBlocks)
        {
            errors.Add($"{name}.ru.md has a different number of code blocks.");
        }
    }

    // Heading levels in order and the number of fenced code blocks; headings inside fences do not count.
    private static (List<int> Headings, int Blocks) Structure(string text)
    {
        var headings = new List<int>();
        var blocks = 0;
        var fenced = false;
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimStart();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (!fenced)
                {
                    blocks++;
                }

                fenced = !fenced;
                continue;
            }

            if (!fenced && line.StartsWith('#'))
            {
                var level = line.TakeWhile(c => c == '#').Count();
                if (level <= 6 && line.Length > level && line[level] == ' ')
                {
                    headings.Add(level);
                }
            }
        }

        return (headings, blocks);
    }
}
