using System.Windows;
using Fleet.Presentation;

namespace Fleet.App.Services;

// Opens and closes the application windows. A window kind needs a registered factory before it can be shown.
public sealed class WindowNavigator : INavigator
{
    private readonly Dictionary<WindowKind, Func<Window>> _factories = new();
    private readonly Dictionary<WindowKind, Window> _open = new();

    public void Register(WindowKind kind, Func<Window> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factories[kind] = factory;
    }

    public void Show(WindowKind window)
    {
        if (_open.TryGetValue(window, out var existing))
        {
            existing.Activate();
            return;
        }

        if (!_factories.TryGetValue(window, out var factory))
        {
            throw new InvalidOperationException($"No window is registered for {window}.");
        }

        var created = factory();
        created.Closed += (_, _) => _open.Remove(window);
        _open[window] = created;
        created.Show();
    }

    public void CloseAllExcept(WindowKind window)
    {
        foreach (var other in _open.Where(pair => pair.Key != window).Select(pair => pair.Value).ToList())
        {
            other.Close();
        }
    }
}
