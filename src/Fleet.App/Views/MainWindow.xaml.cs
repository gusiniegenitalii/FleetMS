using System.Windows;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel shell, UsersViewModel users)
    {
        InitializeComponent();
        DataContext = shell;
        UsersPanel.DataContext = users;
        shell.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.CurrentSection) && shell.CurrentSection == MenuSection.Users)
            {
                await users.Refresh();
            }
        };
    }

    private void OnSignOut(object sender, RoutedEventArgs e) => ((ShellViewModel)DataContext).SignOut();
}
