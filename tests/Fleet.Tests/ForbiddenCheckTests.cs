using Fleet.Checks;

namespace Fleet.Tests;

// The forbidden words are assembled from parts so that the repository scan does not report this file.
public class ForbiddenCheckTests
{
    private static readonly string Todo = "TO" + "DO";
    private static readonly string Fixme = "FIX" + "ME";
    private static readonly string NotImplemented = "NotImplemented" + "Exception";

    [Fact]
    public void Finds_each_forbidden_word_with_its_line()
    {
        var text = $"ok\n// {Todo} later\nthrow new {NotImplemented}();\n// {Fixme}\nthrow new Exception(\"not " + "implemented\");\n";

        var findings = ForbiddenCheck.Scan(new[] { ("src/A.cs", text) });

        Assert.Equal(new[] { 2, 3, 4, 5 }, findings.Select(f => f.Line).Order());
        Assert.All(findings, f => Assert.Equal("src/A.cs", f.Path));
    }

    [Fact]
    public void Finds_the_russian_stub_text()
    {
        var findings = ForbiddenCheck.Scan(new[] { ("src/A.xaml", "<TextBlock Text=\"Не " + "реализовано\" />") });
        Assert.Single(findings);
    }

    [Fact]
    public void Clean_files_and_look_alike_words_pass()
    {
        var text = $"var todos = 1; // {Todo.ToLowerInvariant()} list\nvar {Todo}S = 2;\n";
        Assert.Empty(ForbiddenCheck.Scan(new[] { ("src/A.cs", text), ("src/B.cs", string.Empty) }));
    }

    [Fact]
    public void Handles_windows_line_endings()
    {
        var findings = ForbiddenCheck.Scan(new[] { ("a.cs", $"a\r\n// {Todo}\r\nb") });
        Assert.Equal(2, Assert.Single(findings).Line);
    }

    [Fact]
    public void Command_scans_the_source_folders_and_sets_the_exit_code()
    {
        var root = Path.Combine(Path.GetTempPath(), "fleet-forbidden-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        Directory.CreateDirectory(Path.Combine(root, "src", "obj"));
        File.WriteAllText(Path.Combine(root, "src", "A.cs"), "class A { }");
        File.WriteAllText(Path.Combine(root, "src", "obj", "G.cs"), $"// {Todo}");
        Assert.Equal(0, Program.Run(new[] { "forbidden" }, new StringWriter(), new StringWriter(), root));

        File.WriteAllText(Path.Combine(root, "src", "B.cs"), $"// {Fixme}");
        var output = new StringWriter();
        Assert.Equal(1, Program.Run(new[] { "forbidden" }, output, new StringWriter(), root));
        Assert.Contains("src/B.cs:1", output.ToString(), StringComparison.Ordinal);
    }
}
