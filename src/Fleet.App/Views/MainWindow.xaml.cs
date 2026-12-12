using System.Windows;
using Fleet.Core;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(
        ShellViewModel shell,
        UsersViewModel users,
        VehiclesViewModel vehicles,
        CategoriesViewModel categories,
        ImportViewModel import,
        Func<Vehicle?, VehicleEditViewModel> editFactory,
        Func<Vehicle, VehicleQrViewModel> qrFactory)
    {
        InitializeComponent();
        DataContext = shell;
        UsersPanel.DataContext = users;
        VehiclesPanel.DataContext = vehicles;
        CategoriesPanel.DataContext = categories;
        ImportPanel.DataContext = import;
        VehiclesPanel.OpenEdit = vehicle => new VehicleEditDialog(editFactory(vehicle)) { Owner = this }.ShowDialog();
        VehiclesPanel.OpenQr = vehicle => new VehicleQrDialog(qrFactory(vehicle)) { Owner = this }.ShowDialog();
        shell.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName != nameof(ShellViewModel.CurrentSection))
            {
                return;
            }

            switch (shell.CurrentSection)
            {
                case MenuSection.Users:
                    await users.Refresh();
                    break;
                case MenuSection.Vehicles:
                    await vehicles.Refresh();
                    break;
                case MenuSection.Categories:
                    await categories.Refresh();
                    break;
                case MenuSection.Import:
                    await import.Refresh();
                    break;
            }
        };
    }

    private void OnSignOut(object sender, RoutedEventArgs e) => ((ShellViewModel)DataContext).SignOut();
}
