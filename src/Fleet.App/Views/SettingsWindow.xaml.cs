using System.Windows;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class SettingsWindow : Window
{
    private readonly Action? _onSaved;

    public SettingsWindow(Action? onSaved = null)
    {
        _onSaved = onSaved;
        InitializeComponent();
    }

    private async void OnTestDatabase(object sender, RoutedEventArgs e) =>
        await ((SettingsViewModel)DataContext).TestDatabase(PasswordBox.ReadPassword());

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var result = await ((SettingsViewModel)DataContext).Save(PasswordBox.ReadPassword());
        if (result.Ok)
        {
            PasswordBox.Clear();
            _onSaved?.Invoke();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
