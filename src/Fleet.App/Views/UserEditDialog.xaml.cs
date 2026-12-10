using System.Windows;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class UserEditDialog : Window
{
    public UserEditDialog(UserEditViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Title = Translator.T(Locale.Ru, model.IsNew ? MessageKey.UserEdit_NewTitle : MessageKey.UserEdit_EditTitle);
        LoginBox.IsEnabled = model.IsNew;
        Loaded += (_, _) => (model.IsNew ? LoginBox : (UIElement)PasswordBox).Focus();
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (await ((UserEditViewModel)DataContext).Save(PasswordBox.ReadPassword()))
        {
            DialogResult = true;
        }
    }
}
