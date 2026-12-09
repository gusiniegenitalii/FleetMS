using Fleet.Checks;

namespace Fleet.Tests;

public class DocsCheckTests
{
    private const string Source = "# Title\n\n## Part\n\n```\ncode\n```\n";

    private static string Spec(string mode) => $"# tech.md\n\n**Версия: v2**\n\n**Локализация: {mode}**\n\nBody.\n";

    private static Func<string, string?> Files(Dictionary<string, string> files) =>
        name => files.TryGetValue(name, out var text) ? text : null;

    private static string Translation(string source, string body, string? hash = null) =>
        $"<!-- i18n-source: README.md sha256:{hash ?? DocsCheck.SourceHash(source)} -->\n{body}";

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fleet.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Fleet.sln was not found above the test output.");
    }

    [Theory]
    [InlineData("отложена")]
    [InlineData("включена")]
    public void S0B_2_Accepts_both_modes(string mode) =>
        Assert.Empty(DocsCheck.Check(Spec(mode), Files(new())));

    [Fact]
    public void S0B_2_Rejects_an_unknown_mode()
    {
        var errors = DocsCheck.Check(Spec("частично"), Files(new()));
        Assert.Single(errors);
        Assert.Contains("Unknown", errors[0], StringComparison.Ordinal);
    }

    [Fact]
    public void S0B_2_Rejects_a_spec_without_the_localization_line() =>
        Assert.Single(DocsCheck.Check("# tech.md\n\nNo header.\n", Files(new())));

    [Theory]
    [InlineData("отложена")]
    [InlineData("включена")]
    public void S0B_2_Reports_unfilled_placeholders_in_every_mode(string mode)
    {
        var errors = DocsCheck.Check(Spec(mode) + "\nValue: {" + "{name}}\n", Files(new()));
        Assert.Contains(errors, e => e.Contains("placeholder", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("отложена")]
    [InlineData("включена")]
    public void S0B_2_Reports_the_template_marker_in_every_mode(string mode)
    {
        var errors = DocsCheck.Check(Spec(mode) + "\n" + DocsCheck.TemplateMarker + "\n", Files(new()));
        Assert.Contains(errors, e => e.Contains("marker", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_2_Reports_required_sources_that_do_not_exist()
    {
        var errors = DocsCheck.Check(Spec("отложена"), Files(new() { ["README.md"] = Source }), new[] { "README.md", "SECURITY.md" });
        Assert.Equal(new[] { "SECURITY.md is missing." }, errors);
    }

    [Fact]
    public void S0B_2_Does_not_look_at_translations_while_localization_is_deferred() =>
        Assert.Empty(DocsCheck.Check(Spec("отложена"), Files(new() { ["README.md"] = Source })));

    [Fact]
    public void S0B_2_Reports_a_missing_translation_when_localization_is_enabled()
    {
        var errors = DocsCheck.Check(Spec("включена"), Files(new() { ["README.md"] = Source }));
        Assert.Equal(new[] { "README.ru.md is missing." }, errors);
    }

    [Fact]
    public void S0B_2_Accepts_a_translation_with_the_same_structure()
    {
        var files = new Dictionary<string, string>
        {
            ["README.md"] = Source,
            ["README.ru.md"] = Translation(Source, "# Заголовок\n\n## Часть\n\n```\ncode\n```\n"),
        };
        Assert.Empty(DocsCheck.Check(Spec("включена"), Files(files)));
    }

    [Fact]
    public void S0B_2_Reports_a_stale_hash()
    {
        var files = new Dictionary<string, string>
        {
            ["README.md"] = Source,
            ["README.ru.md"] = Translation(Source, "# Заголовок\n\n## Часть\n\n```\ncode\n```\n", "000000000000"),
        };
        Assert.Contains(DocsCheck.Check(Spec("включена"), Files(files)), e => e.Contains("stale", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_2_Reports_a_translation_without_the_source_header()
    {
        var files = new Dictionary<string, string> { ["README.md"] = Source, ["README.ru.md"] = "# Заголовок\n\n## Часть\n\n```\ncode\n```\n" };
        Assert.Contains(DocsCheck.Check(Spec("включена"), Files(files)), e => e.Contains("header", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_2_Reports_a_different_heading_structure()
    {
        var files = new Dictionary<string, string>
        {
            ["README.md"] = Source,
            ["README.ru.md"] = Translation(Source, "# Заголовок\n\n### Часть\n\n```\ncode\n```\n"),
        };
        Assert.Contains(DocsCheck.Check(Spec("включена"), Files(files)), e => e.Contains("heading", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_2_Reports_a_different_number_of_code_blocks()
    {
        var files = new Dictionary<string, string>
        {
            ["README.md"] = Source,
            ["README.ru.md"] = Translation(Source, "# Заголовок\n\n## Часть\n"),
        };
        Assert.Contains(DocsCheck.Check(Spec("включена"), Files(files)), e => e.Contains("code blocks", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_2_Ignores_headings_inside_code_blocks()
    {
        var source = "# Title\n\n```\n# not a heading\n```\n";
        var files = new Dictionary<string, string>
        {
            ["README.md"] = source,
            ["README.ru.md"] = Translation(source, "# Заголовок\n\n```\n# not a heading\n```\n"),
        };
        Assert.Empty(DocsCheck.Check(Spec("включена"), Files(files)));
    }

    [Fact]
    public void S0B_2_Hash_ignores_the_line_ending_of_the_source()
    {
        var crlf = Source.Replace("\n", "\r\n", StringComparison.Ordinal);
        Assert.Equal(DocsCheck.SourceHash(Source), DocsCheck.SourceHash(crlf));
        Assert.Equal(12, DocsCheck.SourceHash(Source).Length);
        var files = new Dictionary<string, string>
        {
            ["README.md"] = crlf,
            ["README.ru.md"] = Translation(Source, "# Заголовок\r\n\r\n## Часть\r\n\r\n```\r\ncode\r\n```\r\n"),
        };
        Assert.Empty(DocsCheck.Check(Spec("включена"), Files(files)));
    }

    [Fact]
    public void S0B_2_Command_reports_through_the_exit_code()
    {
        var root = Path.Combine(Path.GetTempPath(), "fleet-docs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "tech.md"), Spec("отложена"));
        Assert.Equal(0, Program.Run(new[] { "check-docs" }, new StringWriter(), new StringWriter(), root));

        File.WriteAllText(Path.Combine(root, "tech.md"), Spec("неизвестно"));
        var output = new StringWriter();
        Assert.Equal(1, Program.Run(new[] { "check-docs" }, output, new StringWriter(), root));
        Assert.Contains("error", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void S0B_8_The_project_spec_passes_the_docs_check()
    {
        var root = RepoRoot();
        var errors = DocsCheck.Check(
            File.ReadAllText(Path.Combine(root, "tech.md")),
            name =>
            {
                var path = Path.Combine(root, name);
                return File.Exists(path) ? File.ReadAllText(path) : null;
            });
        Assert.Empty(errors);
    }
}
