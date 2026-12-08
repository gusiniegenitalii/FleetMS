namespace Fleet.Checks;

public static class Program
{
    private static readonly string[] SourceFolders = { "src", "tests", "scripts", "e2e" };
    private static readonly string[] SourceExtensions = { ".cs", ".xaml" };
    private static readonly string[] TestFolders = { "tests", "e2e" };
    private static readonly string[] CsExtension = { ".cs" };

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());

    // Every command prints its findings and returns 1 when something is wrong.
    public static int Run(string[] args, TextWriter output, TextWriter error, string root)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (args.Length == 0)
        {
            error.WriteLine("Commands: check-criteria, check-docs, check-commit-msg, coverage, forbidden.");
            return 1;
        }

        try
        {
            return args[0] switch
            {
                "check-criteria" => RunCriteria(args, output, root),
                "check-docs" => RunDocs(output, root),
                "check-commit-msg" => RunCommit(args, output),
                "coverage" => RunCoverage(args, output, root),
                "forbidden" => RunForbidden(output, root),
                _ => Unknown(args[0], error),
            };
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or FormatException or System.Text.Json.JsonException or System.Xml.XmlException)
        {
            error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int Unknown(string command, TextWriter error)
    {
        error.WriteLine($"Unknown command '{command}'.");
        return 1;
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static IEnumerable<string> SourceFiles(string root, string[] folders, string[] extensions) =>
        folders
            .Select(f => Path.Combine(root, f))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static int RunCriteria(string[] args, TextWriter output, string root)
    {
        var all = CriteriaCheck.Parse(File.ReadAllText(Path.Combine(root, "tech.md")));
        var scope = CriteriaCheck.Through(all, Option(args, "--through"));
        var tests = SourceFiles(root, TestFolders, CsExtension).Select(File.ReadAllText).ToList();
        var missing = CriteriaCheck.Missing(scope, tests);
        foreach (var id in missing)
        {
            output.WriteLine($"error: criterion {id} has no test");
        }

        output.WriteLine($"criteria: {scope.Count(c => !c.Skipped) - missing.Count} of {scope.Count(c => !c.Skipped)} covered");
        return missing.Count == 0 ? 0 : 1;
    }

    private static int RunDocs(TextWriter output, string root)
    {
        var errors = DocsCheck.Check(
            File.ReadAllText(Path.Combine(root, "tech.md")),
            name =>
            {
                var path = Path.Combine(root, name);
                return File.Exists(path) ? File.ReadAllText(path) : null;
            });
        foreach (var message in errors)
        {
            output.WriteLine($"error: {message}");
        }

        return errors.Count == 0 ? 0 : 1;
    }

    private static int RunCommit(string[] args, TextWriter output)
    {
        if (args.Length < 2)
        {
            output.WriteLine("error: pass the commit message file");
            return 1;
        }

        var problem = CommitMsgCheck.Check(File.ReadAllText(args[1]));
        if (problem is not null)
        {
            output.WriteLine($"error: {problem}");
        }

        return problem is null ? 0 : 1;
    }

    private static int RunCoverage(string[] args, TextWriter output, string root)
    {
        var report = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
            ?? Directory.EnumerateFiles(Path.Combine(root, "tests"), "coverage.cobertura.xml", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            ?? throw new FileNotFoundException("No Cobertura report found under tests/.");
        var configPath = Option(args, "--config") ?? Path.Combine(root, "coverage-thresholds.json");
        var xml = File.ReadAllText(report);
        var errors = CoverageCheck.Check(xml, CoverageConfig.Parse(File.ReadAllText(configPath)));
        foreach (var message in errors)
        {
            output.WriteLine($"error: {message}");
        }

        var failing = errors.Select(e => e[..e.IndexOf(':', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).ToList();
        foreach (var gap in CoverageCheck.Uncovered(xml, failing))
        {
            output.WriteLine($"error: {gap}");
        }

        return errors.Count == 0 ? 0 : 1;
    }

    private static int RunForbidden(TextWriter output, string root)
    {
        var files = SourceFiles(root, SourceFolders, SourceExtensions)
            .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f)));
        var findings = ForbiddenCheck.Scan(files);
        foreach (var finding in findings)
        {
            output.WriteLine($"error: {finding.Path}:{finding.Line}: forbidden '{finding.Rule}'");
        }

        return findings.Count == 0 ? 0 : 1;
    }
}
