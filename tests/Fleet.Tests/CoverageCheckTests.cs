using System.Globalization;
using System.Text;
using Fleet.Checks;

namespace Fleet.Tests;

public class CoverageCheckTests
{
    private const string Json = """
        {
          "default": { "lines": 90, "branches": 90, "functions": 90 },
          "packages": { "Fleet.Core": { "lines": 100, "branches": 100, "functions": 100 } },
          "skip": ["Fleet"]
        }
        """;

    private static CoverageConfig Config() => CoverageConfig.Parse(Json);

    // One class with the given line, branch and method hits; the first line carries the branch data.
    private static string Package(string name, int linesHit, int linesTotal, int branchHit = 0, int branchTotal = 0, int methodsHit = 1, int methodsTotal = 1)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"<package name=\"{name}\"><classes><class name=\"C\"><methods>");
        for (var m = 0; m < methodsTotal; m++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<method name=\"M{m}\"><lines><line number=\"{m + 1}\" hits=\"{(m < methodsHit ? 1 : 0)}\" branch=\"False\"/></lines></method>");
        }

        xml.Append("</methods><lines>");
        for (var l = 0; l < linesTotal; l++)
        {
            var hits = l < linesHit ? 1 : 0;
            if (l == 0 && branchTotal > 0)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<line number=\"{l + 1}\" hits=\"{hits}\" branch=\"True\" condition-coverage=\"50% ({branchHit}/{branchTotal})\"/>");
            }
            else
            {
                xml.Append(CultureInfo.InvariantCulture, $"<line number=\"{l + 1}\" hits=\"{hits}\" branch=\"False\"/>");
            }
        }

        xml.Append("</lines></class></classes></package>");
        return xml.ToString();
    }

    private static string Report(params string[] packages) => "<coverage><packages>" + string.Concat(packages) + "</packages></coverage>";

    [Fact]
    public void S0B_4_Passes_at_one_hundred_percent_in_the_core_package() =>
        Assert.Empty(CoverageCheck.Check(Report(Package("Fleet.Core", 100, 100, 4, 4, 10, 10)), Config()));

    [Fact]
    public void S0B_4_Fails_at_ninety_nine_percent_of_lines_in_the_core_package()
    {
        var errors = CoverageCheck.Check(Report(Package("Fleet.Core", 99, 100)), Config());

        var error = Assert.Single(errors);
        Assert.Contains("Fleet.Core: lines", error, StringComparison.Ordinal);
    }

    [Fact]
    public void S0B_4_Fails_when_a_branch_is_missed_in_the_core_package()
    {
        var errors = CoverageCheck.Check(Report(Package("Fleet.Core", 10, 10, 3, 4)), Config());
        Assert.Contains(errors, e => e.Contains("branches", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_4_Fails_when_a_function_never_runs_in_the_core_package()
    {
        var errors = CoverageCheck.Check(Report(Package("Fleet.Core", 10, 10, 0, 0, 9, 10)), Config());
        Assert.Contains(errors, e => e.Contains("functions", StringComparison.Ordinal));
    }

    [Fact]
    public void S0B_4_Other_packages_need_ninety_percent()
    {
        Assert.Empty(CoverageCheck.Check(Report(Package("Fleet.Data", 90, 100, 9, 10, 9, 10)), Config()));
        Assert.Equal(3, CoverageCheck.Check(Report(Package("Fleet.Data", 89, 100, 8, 10, 8, 10)), Config()).Count);
    }

    [Fact]
    public void S0B_4_Skipped_packages_are_ignored() =>
        Assert.Empty(CoverageCheck.Check(Report(Package("Fleet", 0, 100)), Config()));

    [Fact]
    public void S0B_4_Reports_every_package_that_misses_its_threshold()
    {
        var errors = CoverageCheck.Check(Report(Package("Fleet.Core", 99, 100), Package("Fleet.Data", 10, 100)), Config());
        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void S0B_4_Config_without_a_default_is_rejected() =>
        Assert.Throws<System.Text.Json.JsonException>(() => CoverageConfig.Parse("{ \"packages\": {} }"));

    [Fact]
    public void S0B_4_Repository_thresholds_demand_full_coverage_of_the_core_package()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "coverage-thresholds.json")))
        {
            directory = directory.Parent;
        }

        var config = CoverageConfig.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "coverage-thresholds.json")));

        Assert.Equal(new Threshold(100, 100, 100), config.Packages["Fleet.Core"]);
        Assert.Equal(new Threshold(90, 90, 90), config.Default);
        Assert.Contains("Fleet", config.Skip);
    }

    [Fact]
    public void S0B_4_Command_reads_the_report_and_the_config()
    {
        var root = Path.Combine(Path.GetTempPath(), "fleet-cov-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "tests", "Fleet.Tests", "TestResults", "a"));
        File.WriteAllText(Path.Combine(root, "coverage-thresholds.json"), Json);
        var report = Path.Combine(root, "tests", "Fleet.Tests", "TestResults", "a", "coverage.cobertura.xml");

        File.WriteAllText(report, Report(Package("Fleet.Core", 100, 100)));
        Assert.Equal(0, Program.Run(new[] { "coverage" }, new StringWriter(), new StringWriter(), root));

        File.WriteAllText(report, Report(Package("Fleet.Core", 99, 100)));
        var output = new StringWriter();
        Assert.Equal(1, Program.Run(new[] { "coverage" }, output, new StringWriter(), root));
        Assert.Contains("Fleet.Core", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void S0B_4_Command_without_a_report_fails()
    {
        var root = Path.Combine(Path.GetTempPath(), "fleet-cov-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "tests"));
        Assert.Equal(1, Program.Run(new[] { "coverage" }, new StringWriter(), new StringWriter(), root));
    }

    [Fact]
    public void S0B_4_Lists_the_uncovered_lines_and_partial_branches()
    {
        var xml = "<coverage><packages><package name=\"Fleet.Core\"><classes>"
            + "<class name=\"C\" filename=\"src/Fleet.Core/A.cs\"><lines>"
            + "<line number=\"1\" hits=\"1\" branch=\"False\"/>"
            + "<line number=\"2\" hits=\"0\" branch=\"False\"/>"
            + "<line number=\"3\" hits=\"1\" branch=\"True\" condition-coverage=\"50% (1/2)\"/>"
            + "<line number=\"4\" hits=\"1\" branch=\"True\" condition-coverage=\"100% (2/2)\"/>"
            + "</lines></class></classes></package></packages></coverage>";

        var gaps = CoverageCheck.Uncovered(xml, new[] { "Fleet.Core" });

        var gap = Assert.Single(gaps);
        Assert.Contains("A.cs: lines 2; partial branches 3", gap, StringComparison.Ordinal);
        Assert.Empty(CoverageCheck.Uncovered(xml, new[] { "Other" }));
    }
}
