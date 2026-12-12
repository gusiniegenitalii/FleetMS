using System.Windows;
using System.Windows.Controls;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class RequestDetailsView : UserControl
{
    public RequestDetailsView() => InitializeComponent();

    // Set by the request list: reloads the table after a status was changed.
    public Func<Task>? Changed { get; set; }

    private RequestDetailsViewModel Model => (RequestDetailsViewModel)DataContext;

    private async void OnApply(object sender, RoutedEventArgs e)
    {
        var result = await Model.ChangeStatus();
        if (result.Ok && Changed is not null)
        {
            await Changed();
        }
    }

    private void OnOpenAttachment(object sender, RoutedEventArgs e) => Model.OpenAttachment();
}
