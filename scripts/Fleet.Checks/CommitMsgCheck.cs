using System.Text.RegularExpressions;

namespace Fleet.Checks;

public static class CommitMsgCheck
{
    private const int MaxSummary = 50;

    private static readonly Regex Subject = new(
        @"^(?<type>[a-z]+)(?:\((?<scope>[^)]*)\))?: (?<summary>.*)$",
        RegexOptions.CultureInvariant);

    private static readonly string[] Types = { "feat", "fix", "test", "refactor", "chore", "docs" };

    // Returns the problem or null when the message is fine. Only the subject line counts;
    // git comment lines are ignored, merge and revert subjects are not checked.
    public static string? Check(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var subject = message.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .FirstOrDefault(l => !l.StartsWith('#'))?.TrimEnd() ?? string.Empty;
        if (subject.Length == 0)
        {
            return "The message is empty.";
        }

        if (subject.StartsWith("Merge ", StringComparison.Ordinal) || subject.StartsWith("Revert \"", StringComparison.Ordinal))
        {
            return null;
        }

        var match = Subject.Match(subject);
        if (!match.Success)
        {
            return "Use the form type(scope): summary.";
        }

        if (!Types.Contains(match.Groups["type"].Value, StringComparer.Ordinal))
        {
            return "The type must be one of feat, fix, test, refactor, chore, docs.";
        }

        if (!match.Groups["scope"].Success || !Regex.IsMatch(match.Groups["scope"].Value, "^[a-z0-9-]+$", RegexOptions.CultureInvariant))
        {
            return "The scope is required: lowercase Latin letters, digits and hyphens.";
        }

        var summary = match.Groups["summary"].Value;
        if (summary.Length == 0 || char.IsWhiteSpace(summary[0]))
        {
            return "The summary is empty.";
        }

        if (char.IsUpper(summary[0]))
        {
            return "The summary starts with a lowercase letter.";
        }

        if (summary.EndsWith('.'))
        {
            return "The summary has no trailing period.";
        }

        return summary.Length > MaxSummary ? $"The summary is longer than {MaxSummary} characters." : null;
    }
}
