using System.Windows.Controls;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class RequestsView : UserControl
{
    public RequestsView()
    {
        InitializeComponent();
        NumberColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_ColumnNumber);
        VehicleColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_ColumnVehicle);
        CategoryColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_FilterCategory);
        UrgencyColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_FilterUrgency);
        StatusColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_FilterStatus);
        DateColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_ColumnDate);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is RequestsViewModel model)
            {
                DetailsPanel.Changed = () => model.Refresh();
                model.PropertyChanged += async (_, args) =>
                {
                    if (args.PropertyName is nameof(RequestsViewModel.Query) or nameof(RequestsViewModel.StatusFilter)
                        or nameof(RequestsViewModel.UrgencyFilter) or nameof(RequestsViewModel.CategoryFilter))
                    {
                        await model.Refresh();
                    }
                };
            }
        };
    }

    private RequestsViewModel Model => (RequestsViewModel)DataContext;

    private async void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => await Model.Open(Grid.SelectedItem as RequestListItem);
}
