using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class NotificationsView : UserControl
{
    public NotificationsView()
    {
        InitializeComponent();
        StateColumn.Header = Translator.T(Locale.Ru, MessageKey.Notifications_ColumnState);
        TextColumn.Header = Translator.T(Locale.Ru, MessageKey.Notifications_ColumnText);
        TimeColumn.Header = Translator.T(Locale.Ru, MessageKey.Notifications_ColumnTime);
    }

    // Set by the main window: shows the request of a notification.
    public Func<long, Task>? OpenRequest { get; set; }

    private NotificationsViewModel Model => (NotificationsViewModel)DataContext;

    private async void OnMarkRead(object sender, RoutedEventArgs e) => await Model.MarkRead(Grid.SelectedItem as NotificationItem);

    private async void OnMarkAll(object sender, RoutedEventArgs e) => await Model.MarkAllRead();

    private async void OnOpen(object sender, MouseButtonEventArgs e)
    {
        if (Grid.SelectedItem is NotificationItem item && OpenRequest is not null)
        {
            await OpenRequest(item.RequestId);
        }
    }
}
