using System.Text.RegularExpressions;
using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.Tests;

public class I18nTests
{
    private static readonly string[] AllowedNonLatinFiles =
    {
        "src/Fleet.Presentation/I18n/Messages.ru.cs",
        "src/Fleet.Core/SheetHeaders.cs",
    };

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fleet.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Fleet.sln was not found above the test output.");
    }

    private static IEnumerable<string> SourceFiles(params string[] extensions)
    {
        var root = RepoRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "src"), "*", SearchOption.AllDirectories)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_message_key_has_a_non_empty_text()
    {
        foreach (var key in Enum.GetValues<MessageKey>())
        {
            Assert.False(string.IsNullOrWhiteSpace(Translator.T(Locale.Ru, key)));
        }
    }

    [Fact]
    public void Every_error_code_has_an_error_key()
    {
        foreach (var code in Enum.GetValues<ErrorCode>())
        {
            Assert.True(Enum.TryParse<MessageKey>("Error_" + code, out _));
        }
    }

    [Fact]
    public void Placeholders_are_well_formed()
    {
        var placeholder = new Regex(@"\{[^{}]*\}");
        var name = new Regex(@"^\{[a-z][A-Za-z0-9]*\}$");
        foreach (var key in Enum.GetValues<MessageKey>())
        {
            var text = Translator.T(Locale.Ru, key);
            foreach (Match match in placeholder.Matches(text))
            {
                Assert.True(name.IsMatch(match.Value));
            }

            var rest = placeholder.Replace(text, string.Empty);
            Assert.DoesNotContain('{', rest);
            Assert.DoesNotContain('}', rest);
        }
    }

    [Fact]
    public void Placeholders_are_replaced_by_name()
    {
        var text = Translator.T(Locale.Ru, MessageKey.Pager_Page, ("page", 2), ("count", 5));
        Assert.DoesNotContain('{', text);
        Assert.Contains("2", text, StringComparison.Ordinal);
        Assert.Contains("5", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_key_named_in_xaml_exists()
    {
        var names = Enum.GetNames<MessageKey>().ToHashSet(StringComparer.Ordinal);
        var reference = new Regex(@"Texts\[(\w+)\]");
        foreach (var file in SourceFiles(".xaml"))
        {
            foreach (Match match in reference.Matches(File.ReadAllText(file)))
            {
                Assert.True(names.Contains(match.Groups[1].Value), $"{file}: {match.Groups[1].Value}");
            }
        }
    }

    [Fact]
    public void Only_the_dictionary_and_sheet_headers_hold_non_latin_letters()
    {
        var root = RepoRoot();
        foreach (var file in SourceFiles(".cs", ".xaml"))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (AllowedNonLatinFiles.Contains(relative, StringComparer.Ordinal))
            {
                continue;
            }

            var offender = File.ReadAllText(file).FirstOrDefault(ch => char.IsLetter(ch) && ch > '\u007F');
            Assert.True(offender == default, $"{relative} holds the non-Latin letter U+{(int)offender:X4}");
        }
    }
}
