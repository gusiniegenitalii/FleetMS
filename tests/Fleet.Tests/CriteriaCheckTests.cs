using Fleet.Checks;

namespace Fleet.Tests;

public class CriteriaCheckTests
{
    private static readonly string Spec = string.Join(
        "\n",
        "## 14. Rules",
        "",
        "**Критерии приёмки:**",
        "",
        "1. Not a slice criterion.",
        "",
        "## 15. Стадии и слайсы",
        "",
        "### Слайс 0A: каркас",
        "",
        "**Критерии приёмки:**",
        "",
        "1. First.",
        "2. Checked by hand. (ручной)",
        "3. Checked by a job. (CI: gate)",
        "",
        "**Тесты:** `X`",
        "",
        "### Слайс 1: вход",
        "",
        "**Критерии приёмки:**",
        "",
        "1. One.",
        "2. Two.",
        "",
        "## 16. Review");

    private static string TempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "fleet-checks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "tests"));
        return root;
    }

    [Fact]
    public void S0B_1_Parses_ids_from_the_slice_label_and_item_number()
    {
        var criteria = CriteriaCheck.Parse(Spec);

        Assert.Equal(new[] { "S0A.1", "S0A.2", "S0A.3", "S1.1", "S1.2" }, criteria.Select(c => c.Id));
        Assert.Equal(new[] { false, true, true, false, false }, criteria.Select(c => c.Skipped));
    }

    [Fact]
    public void S0B_1_Reports_the_ids_without_a_test()
    {
        var criteria = CriteriaCheck.Parse(Spec);

        var missing = CriteriaCheck.Missing(criteria, new[] { "public void S0A_1_Works() { } // S1.1" });

        Assert.Equal(new[] { "S1.2" }, missing);
    }

    [Theory]
    [InlineData("S1.2")]
    [InlineData("S1_2")]
    [InlineData("s1_2")]
    [InlineData("[Fact(DisplayName = \"S1.2: rejects empty input\")]")]
    [InlineData("public void S1_2_RejectsEmptyInput() { }")]
    public void S0B_1_Accepts_the_dot_underscore_and_any_case(string testText)
    {
        var criteria = CriteriaCheck.Parse(Spec).Where(c => c.Slice == "1").ToList();

        var missing = CriteriaCheck.Missing(criteria, new[] { "S1.1 " + testText });

        Assert.Empty(missing);
    }

    [Fact]
    public void S0B_1_Does_not_confuse_a_longer_number_with_a_shorter_one()
    {
        var criteria = CriteriaCheck.Parse(Spec).Where(c => c.Id == "S1.2").ToList();

        Assert.Equal(new[] { "S1.2" }, CriteriaCheck.Missing(criteria, new[] { "S1.20 and S1_21" }));
    }

    [Fact]
    public void S0B_1_Reads_only_the_stages_section()
    {
        Assert.DoesNotContain(CriteriaCheck.Parse(Spec), c => c.Text.Contains("Not a slice", StringComparison.Ordinal));
        Assert.Empty(CriteriaCheck.Parse("no sections here"));
    }

    [Fact]
    public void S0B_1_Through_keeps_the_named_slice_and_the_earlier_ones()
    {
        var all = CriteriaCheck.Parse(Spec);

        Assert.Equal(3, CriteriaCheck.Through(all, "0A").Count);
        Assert.Equal(5, CriteriaCheck.Through(all, "1").Count);
        Assert.Equal(5, CriteriaCheck.Through(all, null).Count);
        Assert.Throws<ArgumentException>(() => CriteriaCheck.Through(all, "Z"));
    }

    [Fact]
    public void S0B_1_Command_exits_with_one_when_a_criterion_has_no_test()
    {
        var root = TempRoot();
        File.WriteAllText(Path.Combine(root, "tech.md"), Spec);
        File.WriteAllText(Path.Combine(root, "tests", "A.cs"), "// S0A.1 only");
        var output = new StringWriter();

        var code = Program.Run(new[] { "check-criteria" }, output, new StringWriter(), root);

        Assert.Equal(1, code);
        Assert.Contains("S1.1", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void S0B_1_Command_exits_with_zero_when_every_criterion_has_a_test()
    {
        var root = TempRoot();
        File.WriteAllText(Path.Combine(root, "tech.md"), Spec);
        File.WriteAllText(Path.Combine(root, "tests", "A.cs"), "// S0A.1 S1.1 S1.2");

        Assert.Equal(0, Program.Run(new[] { "check-criteria" }, new StringWriter(), new StringWriter(), root));
    }

    [Fact]
    public void S0B_1_Command_limits_the_check_to_the_named_slice()
    {
        var root = TempRoot();
        File.WriteAllText(Path.Combine(root, "tech.md"), Spec);
        File.WriteAllText(Path.Combine(root, "tests", "A.cs"), "// S0A.1");

        Assert.Equal(0, Program.Run(new[] { "check-criteria", "--through", "0A" }, new StringWriter(), new StringWriter(), root));
        Assert.Equal(1, Program.Run(new[] { "check-criteria", "--through", "Z" }, new StringWriter(), new StringWriter(), root));
    }
}
