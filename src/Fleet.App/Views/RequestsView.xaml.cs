using System.Windows.Controls;
using System.Windows.Threading;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class RequestsView : UserControl
{
    // The table is reloaded when the typing pauses, not on every key.
    private readonly DispatcherTimer _queryTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };

    public RequestsView()
    {
        InitializeComponent();
        _queryTimer.Tick += async (_, _) =>
        {
            _queryTimer.Stop();
            await Model.Refresh();
        };
        Unloaded += (_, _) => _queryTimer.Stop();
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
                    if (args.PropertyName == nameof(RequestsViewModel.Query))
                    {
                        _queryTimer.Stop();
                        _queryTimer.Start();
                    }
                    else if (args.PropertyName is nameof(RequestsViewModel.StatusFilter)
                        or nameof(RequestsViewModel.UrgencyFilter) or nameof(RequestsViewModel.CategoryFilter))
                    {
                        _queryTimer.Stop();
                        await model.Refresh();
                    }
                };
            }
        };
    }

    private RequestsViewModel Model => (RequestsViewModel)DataContext;

    private async void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => await Model.Open(Grid.SelectedItem as RequestListItem);
}
