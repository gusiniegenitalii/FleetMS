using Fleet.Checks;

namespace Fleet.Tests;

public class CommitMsgCheckTests
{
    [Theory]
    [InlineData("feat(requests): add status filter")]
    [InlineData("fix(data): keep the order")]
    [InlineData("test(import): cover empty description case")]
    [InlineData("chore(build-tools): bump sdk")]
    [InlineData("docs(readme): describe setup")]
    [InlineData("refactor(core): split text helpers")]
    [InlineData("Merge branch 'x'")]
    [InlineData("Revert \"feat(a): b\"")]
    [InlineData("feat(a): 2fa notes")]
    public void S0B_3_Accepts_the_allowed_forms(string message) =>
        Assert.Null(CommitMsgCheck.Check(message));

    [Theory]
    [InlineData("wip(a): add x")]
    [InlineData("feat: add x")]
    [InlineData("feat(): add x")]
    [InlineData("feat(Req): add x")]
    [InlineData("feat(a b): add x")]
    [InlineData("feat(a): Add x")]
    [InlineData("feat(a): add x.")]
    [InlineData("feat(a):add x")]
    [InlineData("feat(a): ")]
    [InlineData("add x")]
    [InlineData("")]
    [InlineData("   ")]
    public void S0B_3_Rejects_the_forbidden_forms(string message) =>
        Assert.NotNull(CommitMsgCheck.Check(message));

    [Fact]
    public void S0B_3_Summary_limit_is_fifty_characters()
    {
        Assert.Null(CommitMsgCheck.Check("feat(a): " + new string('x', 50)));
        Assert.NotNull(CommitMsgCheck.Check("feat(a): " + new string('x', 51)));
    }

    [Fact]
    public void S0B_3_Looks_only_at_the_subject_and_skips_git_comments()
    {
        Assert.Null(CommitMsgCheck.Check("feat(a): add x\r\n\r\nBody that explains why. With a period."));
        Assert.Null(CommitMsgCheck.Check("# comment\nfeat(a): add x"));
        Assert.NotNull(CommitMsgCheck.Check("# only a comment"));
    }

    [Fact]
    public void S0B_3_Command_reads_the_message_file()
    {
        var file = Path.Combine(Path.GetTempPath(), "msg-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "feat(a): add x");
        Assert.Equal(0, Program.Run(new[] { "check-commit-msg", file }, new StringWriter(), new StringWriter(), "."));

        File.WriteAllText(file, "Bad message");
        var output = new StringWriter();
        Assert.Equal(1, Program.Run(new[] { "check-commit-msg", file }, output, new StringWriter(), "."));
        Assert.Contains("error", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, Program.Run(new[] { "check-commit-msg" }, new StringWriter(), new StringWriter(), "."));
    }

    [Fact]
    public void S0B_3_Unknown_command_and_no_arguments_fail()
    {
        Assert.Equal(1, Program.Run(Array.Empty<string>(), new StringWriter(), new StringWriter(), "."));
        Assert.Equal(1, Program.Run(new[] { "nonsense" }, new StringWriter(), new StringWriter(), "."));
    }
}
