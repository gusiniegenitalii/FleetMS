using System.Globalization;

namespace Fleet.Presentation.I18n;

public enum Locale
{
    Ru,
}

public static class Translator
{
    // Placeholders look like {name}; a placeholder without a value stays in the text.
    public static string T(Locale locale, MessageKey key, params (string Name, object? Value)[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var template = Lookup(locale, key);
        foreach (var (name, value) in values)
        {
            template = template.Replace("{" + name + "}", (value is null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture)!), StringComparison.Ordinal);
        }

        return template;
    }

    private static string Lookup(Locale locale, MessageKey key) => locale switch
    {
        Locale.Ru => MessagesRu.Texts.TryGetValue(key, out var text)
            ? text
            : throw new KeyNotFoundException($"No text for {key}."),
        _ => throw new ArgumentOutOfRangeException(nameof(locale)),
    };
}

// What XAML binds to: {Binding Texts[Title_Main]}.
public sealed class TextAccessor(Locale locale)
{
    public string this[MessageKey key] => Translator.T(locale, key);
}
