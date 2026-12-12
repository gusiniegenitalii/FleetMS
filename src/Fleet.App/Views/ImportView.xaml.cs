using System.Windows;
using System.Windows.Controls;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class ImportView : UserControl
{
    public ImportView() => InitializeComponent();

    private async void OnRun(object sender, RoutedEventArgs e) => await ((ImportViewModel)DataContext).RunImport();
}
