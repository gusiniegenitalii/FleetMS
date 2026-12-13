using System.Windows;
using Fleet.Core;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class VehicleDetailsView : Window
{
    public VehicleDetailsView(VehicleDetailsViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Loaded += async (_, _) => await model.Load();
    }

    // Set by the main window: opens the edit and the QR dialogs for the vehicle of the card.
    public Action<Vehicle>? OpenEdit { get; set; }

    public Action<Vehicle>? OpenQr { get; set; }

    private VehicleDetailsViewModel Model => (VehicleDetailsViewModel)DataContext;

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        OpenEdit?.Invoke(Model.Vehicle);
        await Model.Load();
    }

    private void OnQr(object sender, RoutedEventArgs e) => OpenQr?.Invoke(Model.Vehicle);
}
