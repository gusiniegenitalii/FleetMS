using System.Windows;
using Fleet.App.Views;
using Fleet.Presentation;

namespace Fleet.App.Services;

public sealed class WindowsFaultDialog : IFaultDialog
{
    public Task ShowDatabaseUnavailable(string text, Func<Task<bool>> retry)
    {
        new FaultDialog(text, retry) { Owner = ActiveWindow() }.ShowDialog();
        return Task.CompletedTask;
    }

    public void ShowUnexpected(string text) =>
        new FaultDialog(text, null) { Owner = ActiveWindow() }.ShowDialog();

    // A window that has been closed or never shown cannot own a dialog, so the owner is the one the user is working in.
    private static Window? ActiveWindow() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
}
