using System.Windows;
using System.Windows.Controls;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class AnalyticsView : UserControl
{
    public AnalyticsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AnalyticsViewModel model)
            {
                model.PropertyChanged += async (_, args) =>
                {
                    if (args.PropertyName == nameof(AnalyticsViewModel.PeriodFilter))
                    {
                        await model.Refresh();
                    }
                };
            }
        };
    }

    private AnalyticsViewModel Model => (AnalyticsViewModel)DataContext;

    // A column title cannot be bound inside a template, so each table takes its titles from its block when it loads.
    private void OnTableLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is DataGrid { DataContext: StatBlock block } grid && grid.Columns.Count == 2)
        {
            grid.Columns[0].Header = block.LabelHeader;
            grid.Columns[1].Header = block.ValueHeader;
        }
    }

    private async void OnExport(object sender, RoutedEventArgs e) => await Model.ExportCsv();
}
