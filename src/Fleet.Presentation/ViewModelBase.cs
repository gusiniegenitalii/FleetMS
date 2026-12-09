using CommunityToolkit.Mvvm.ComponentModel;
using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation;

public abstract class ViewModelBase : ObservableObject
{
    public TextAccessor Texts { get; } = new(Locale.Ru);

    // The user-facing text of an error code (the dictionary has an Error_<code> key for each).
    protected static string Message(ErrorCode code) =>
        Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));
}
