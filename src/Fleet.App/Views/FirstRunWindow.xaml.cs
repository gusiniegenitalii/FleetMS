using System.Windows;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class FirstRunWindow : Window
{
    public FirstRunWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoginBox.FocusInput();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is FirstRunViewModel model)
            {
                model.PasswordCleared += (_, _) => PasswordBox.Clear();
            }
        };
    }

    private async void OnCreate(object sender, RoutedEventArgs e) =>
        await ((FirstRunViewModel)DataContext).Create(PasswordBox.ReadPassword());
}
