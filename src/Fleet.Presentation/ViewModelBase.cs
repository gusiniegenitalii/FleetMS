using CommunityToolkit.Mvvm.ComponentModel;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation;

public abstract class ViewModelBase : ObservableObject
{
    public TextAccessor Texts { get; } = new(Locale.Ru);
}
