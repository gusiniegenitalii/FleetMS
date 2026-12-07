using System.Windows;
using Fleet.App.Controls;
using Fleet.Presentation;

namespace Fleet.App.Services;

public sealed class WindowsDialogs : IDialogs
{
    public Task<bool> Confirm(string title, string message, string confirmText)
    {
        var dialog = new ConfirmDialog(title, message, confirmText) { Owner = Application.Current.MainWindow };
        return Task.FromResult(dialog.ShowDialog() == true);
    }
}
