using System.Collections.Immutable;
using System.Reflection;
using Fleet.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Fleet.Tests;

// Compiles small fixtures with Roslyn and runs the analyzers that the build uses.
public class LintRulesTests
{
    private static readonly List<string> LoadProblems = new();

    private const string Banned = "RS0030";

    private const string Skipped = "xUnit1004";

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fleet.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Fleet.sln was not found above the test output.");
    }

    private static string PackagesRoot()
    {
        var custom = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        return string.IsNullOrWhiteSpace(custom)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages")
            : custom;
    }

    // The C# banned API analyzer lives in its own assembly and needs the shared one, which sits one folder up.
    private static List<DiagnosticAnalyzer> LoadBannedApiAnalyzers()
    {
        var cs = FindAnalyzerDll("microsoft.codeanalysis.bannedapianalyzers", "Microsoft.CodeAnalysis.CSharp.BannedApiAnalyzers.dll");
        var shared = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(cs))!, "Microsoft.CodeAnalysis.BannedApiAnalyzers.dll");
        if (File.Exists(shared))
        {
            Assembly.LoadFrom(shared);
        }

        return LoadAnalyzers(cs);
    }

    private static string FindAnalyzerDll(string package, string dll)
    {
        var versions = Directory.GetDirectories(Path.Combine(PackagesRoot(), package))
            .OrderBy(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0))
            .ToList();
        var path = Path.Combine(versions[^1], "analyzers", "dotnet", "cs", dll);
        return File.Exists(path) ? path : throw new FileNotFoundException(path);
    }

    private static List<DiagnosticAnalyzer> LoadAnalyzers(string path)
    {
        var assembly = Assembly.LoadFrom(path);
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            LoadProblems.AddRange(ex.LoaderExceptions.Where(e => e is not null).Select(e => e!.Message));
            types = ex.Types.Where(t => t is not null).ToArray()!;
        }

        return types
            .Where(t => !t.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (DiagnosticAnalyzer)Activator.CreateInstance(t)!)
            .ToList();
    }

    private static async Task<List<string>> DiagnosticIds(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();
        var compilation = CSharpCompilation.Create(
            "Fixture",
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var analyzers = LoadBannedApiAnalyzers()
            .Concat(LoadAnalyzers(FindAnalyzerDll("xunit.analyzers", "xunit.analyzers.dll")))
            .ToImmutableArray();
        var options = new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(
            new TextFile(File.ReadAllText(Path.Combine(RepoRoot(), "BannedSymbols.txt")))));
        var diagnostics = await compilation.WithAnalyzers(analyzers, options).GetAnalyzerDiagnosticsAsync();
        return diagnostics.Select(d => d.Id).ToList();
    }

    [Fact]
    public void S0A_8_Banned_api_analyzer_loads()
    {
        var loaded = LoadBannedApiAnalyzers();
        Assert.True(loaded.Count > 0, $"problems: {string.Join(" ; ", LoadProblems.Distinct())}");
    }

    [Fact]
    public async Task S0A_8_Raw_sql_queries_are_reported()
    {
        const string source = """
            using Microsoft.EntityFrameworkCore;
            public class C { public void S0A_8_M(DbSet<string> set) { _ = set.FromSqlRaw("select 1"); } }
            """;
        Assert.Contains(Banned, await DiagnosticIds(source));
    }

    [Fact]
    public async Task S0A_8_Raw_sql_commands_are_reported()
    {
        const string source = """
            using Microsoft.EntityFrameworkCore;
            public class C { public void S0A_8_M(DbContext context) { context.Database.ExecuteSqlRaw("select 1"); } }
            """;
        Assert.Contains(Banned, await DiagnosticIds(source));
    }

    [Fact]
    public async Task S0A_8_Starting_a_process_from_a_string_is_reported()
    {
        const string source = """
            public class C { public void S0A_8_M() { System.Diagnostics.Process.Start("cmd"); } }
            """;
        Assert.Contains(Banned, await DiagnosticIds(source));
    }

    [Fact]
    public async Task S0A_8_Skipped_tests_are_reported()
    {
        const string source = """
            public class C { [Xunit.Fact(Skip = "later")] public void S0A_8_T() { } }
            """;
        Assert.Contains(Skipped, await DiagnosticIds(source));
    }

    [Fact]
    public async Task S0A_8_Safe_constructs_pass()
    {
        const string source = """
            using Microsoft.EntityFrameworkCore;
            public class C
            {
                public void S0A_8_M(DbSet<string> set, DbContext context, string name)
                {
                    _ = set.FromSql($"select {name}");
                    context.Database.ExecuteSql($"select {name}");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd") { UseShellExecute = true });
                }

                [Xunit.Fact]
                public void S0A_8_T() { }
            }
            """;
        var ids = await DiagnosticIds(source);
        Assert.DoesNotContain(Banned, ids);
        Assert.DoesNotContain(Skipped, ids);
    }

    private sealed class TextFile(string text) : AdditionalText
    {
        public override string Path => "BannedSymbols.txt";

        public override SourceText? GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }
}
