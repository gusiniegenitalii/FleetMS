using System.Windows.Controls;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class HistoryView : UserControl
{
    private HistoryViewModel Model => (HistoryViewModel)DataContext;

    private async void OnExport(object sender, System.Windows.RoutedEventArgs e) => await Model.ExportCsv();

    public HistoryView()
    {
        InitializeComponent();
        VehicleColumn.Header = Translator.T(Locale.Ru, MessageKey.History_FilterVehicle);
        CategoryColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_FilterCategory);
        DescriptionColumn.Header = Translator.T(Locale.Ru, MessageKey.History_ColumnDescription);
        DurationColumn.Header = Translator.T(Locale.Ru, MessageKey.History_ColumnDuration);
        StatusColumn.Header = Translator.T(Locale.Ru, MessageKey.Requests_FilterStatus);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is HistoryViewModel model)
            {
                model.PropertyChanged += async (_, args) =>
                {
                    if (args.PropertyName is nameof(HistoryViewModel.VehicleFilter) or nameof(HistoryViewModel.CategoryFilter)
                        or nameof(HistoryViewModel.PeriodFilter) or nameof(HistoryViewModel.ScopeFilter))
                    {
                        await model.Refresh();
                    }
                };
            }
        };
    }
}
