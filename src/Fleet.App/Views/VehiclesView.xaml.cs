using System.Windows;
using System.Windows.Controls;
using Fleet.Core;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class VehiclesView : UserControl
{
    public VehiclesView()
    {
        InitializeComponent();
        NumberColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_FleetNumber);
        PlateColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Plate);
        MakeColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Make);
        ModelColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Model);
        MileageColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_Mileage);
        ServiceColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_LastService);
        ActiveColumn.Header = Translator.T(Locale.Ru, MessageKey.Users_ColumnActive);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is VehiclesViewModel model)
            {
                model.PropertyChanged += async (_, args) =>
                {
                    if (args.PropertyName is nameof(VehiclesViewModel.Query) or nameof(VehiclesViewModel.ShowInactive))
                    {
                        await model.Refresh();
                    }
                };
            }
        };
    }

    // Set by the main window: opens the edit and the QR dialogs for a vehicle (null means a new one).
    public Action<Vehicle?>? OpenEdit { get; set; }

    public Action<Vehicle>? OpenQr { get; set; }

    public Action<Vehicle>? OpenDetails { get; set; }

    private VehiclesViewModel Model => (VehiclesViewModel)DataContext;

    private Vehicle? Selected => Grid.SelectedItem as Vehicle;

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Selected is { } vehicle)
        {
            OpenDetails?.Invoke(vehicle);
        }
    }

    private void OnCreate(object sender, RoutedEventArgs e) => OpenEdit?.Invoke(null);

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is { } vehicle)
        {
            OpenEdit?.Invoke(vehicle);
        }
    }

    private void OnQr(object sender, RoutedEventArgs e)
    {
        if (Selected is { } vehicle)
        {
            OpenQr?.Invoke(vehicle);
        }
    }

    private async void OnActivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } vehicle)
        {
            await Model.SetActive(vehicle, true);
        }
    }

    private async void OnDeactivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } vehicle)
        {
            await Model.SetActive(vehicle, false);
        }
    }
}
