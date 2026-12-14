using System.Windows;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ((AboutViewModel)DataContext).Load();
    }
}
