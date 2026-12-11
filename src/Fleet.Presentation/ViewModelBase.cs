using CommunityToolkit.Mvvm.ComponentModel;
using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation;

// Ok is true when the command did its work. A false result without an error means the command was ignored:
// the role may not run it, or the previous command is still running. Nothing changes in that case.
public readonly record struct CommandResult(bool Ok, ErrorCode? Error)
{
    public static CommandResult Success => new(true, null);

    public static CommandResult Ignored => new(false, null);

    public static CommandResult Failed(ErrorCode code) => new(false, code);
}

public abstract class ViewModelBase : ObservableObject
{
    public TextAccessor Texts { get; } = new(Locale.Ru);

    // The user-facing text of an error code (the dictionary has an Error_<code> key for each).
    protected static string Message(ErrorCode code) =>
        Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));
}
