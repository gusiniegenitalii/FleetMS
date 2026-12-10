using System.Windows;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoginBox.FocusInput();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is LoginViewModel model)
            {
                model.PasswordCleared += (_, _) => PasswordBox.Clear();
            }
        };
    }

    private void OnSignIn(object sender, RoutedEventArgs e) =>
        ((LoginViewModel)DataContext).SignInCommand.Execute(PasswordBox.ReadPassword());

    private void OnOpenSettings(object sender, RoutedEventArgs e) => ((LoginViewModel)DataContext).OpenSettings();
}
