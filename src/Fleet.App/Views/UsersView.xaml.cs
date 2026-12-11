using System.Windows;
using System.Windows.Controls;
using Fleet.Core;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class UsersView : UserControl
{
    public UsersView()
    {
        InitializeComponent();
        LoginColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Login);
        NameColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_DisplayName);
        RoleColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Role);
        ActiveColumn.Header = Translator.T(Locale.Ru, MessageKey.Users_ColumnActive);
    }

    private UsersViewModel Model => (UsersViewModel)DataContext;

    private User? Selected => Grid.SelectedItem as User;

    private void OnCreate(object sender, RoutedEventArgs e) => Edit(null);

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is { } user)
        {
            Edit(user);
        }
    }

    private async void OnActivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } user)
        {
            await Model.SetActive(user.Id, true);
        }
    }

    private async void OnDeactivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } user)
        {
            await Model.SetActive(user.Id, false);
        }
    }

    private void Edit(User? user) =>
        new UserEditDialog(new UserEditViewModel(Model, user)) { Owner = Window.GetWindow(this) }.ShowDialog();
}
