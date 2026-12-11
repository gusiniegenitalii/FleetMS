using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeNavigator : INavigator
{
    public List<WindowKind> Shown { get; } = new();

    public List<WindowKind> KeptOpen { get; } = new();

    public void Show(WindowKind window) => Shown.Add(window);

    public void CloseAllExcept(WindowKind window) => KeptOpen.Add(window);
}
