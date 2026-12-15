using System.Windows;
using Fleet.Core;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(
        ShellViewModel shell,
        RequestsViewModel requests,
        UsersViewModel users,
        VehiclesViewModel vehicles,
        CategoriesViewModel categories,
        ImportViewModel import,
        HistoryViewModel history,
        NotificationsViewModel notifications,
        AnalyticsViewModel analytics,
        Func<Vehicle?, VehicleEditViewModel> editFactory,
        Func<Vehicle, VehicleQrViewModel> qrFactory,
        Func<Vehicle, VehicleDetailsViewModel> detailsFactory)
    {
        InitializeComponent();
        DataContext = shell;
        RequestsPanel.DataContext = requests;
        UsersPanel.DataContext = users;
        VehiclesPanel.DataContext = vehicles;
        CategoriesPanel.DataContext = categories;
        ImportPanel.DataContext = import;
        HistoryPanel.DataContext = history;
        NotificationsPanel.DataContext = notifications;
        AnalyticsPanel.DataContext = analytics;
        NotificationsPanel.OpenRequest = async id =>
        {
            shell.Navigate(MenuSection.Requests);
            await requests.Refresh();
            await requests.Details.Load(id);
        };
        VehiclesPanel.OpenEdit = vehicle => new VehicleEditDialog(editFactory(vehicle)) { Owner = this }.ShowDialog();
        VehiclesPanel.OpenQr = vehicle => new VehicleQrDialog(qrFactory(vehicle)) { Owner = this }.ShowDialog();
        VehiclesPanel.OpenDetails = vehicle =>
        {
            var card = new VehicleDetailsView(detailsFactory(vehicle)) { Owner = this };
            card.OpenEdit = edited => new VehicleEditDialog(editFactory(edited)) { Owner = card }.ShowDialog();
            card.OpenQr = coded => new VehicleQrDialog(qrFactory(coded)) { Owner = card }.ShowDialog();
            card.ShowDialog();
        };
        shell.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName != nameof(ShellViewModel.CurrentSection))
            {
                return;
            }

            switch (shell.CurrentSection)
            {
                case MenuSection.Requests:
                    await requests.Refresh();
                    break;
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
                case MenuSection.History:
                    await history.Refresh();
                    break;
                case MenuSection.Notifications:
                    await notifications.Refresh();
                    break;
                case MenuSection.Analytics:
                    await analytics.Refresh();
                    break;
            }
        };
    }

    // Set by the application: opens the "About" window.
    public Action? OpenAbout { get; set; }

    // Set by the application: opens the settings window; only an administrator can change the values there.
    public Action? OpenSettings { get; set; }

    private void OnAbout(object sender, RoutedEventArgs e) => OpenAbout?.Invoke();

    private void OnSettings(object sender, RoutedEventArgs e) => OpenSettings?.Invoke();

    private void OnSignOut(object sender, RoutedEventArgs e) => ((ShellViewModel)DataContext).SignOut();
}
