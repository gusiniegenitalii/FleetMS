using System.Windows;
using Fleet.Presentation.I18n;

namespace Fleet.App.Views;

// Tells about a fault. With a retry function it offers "Repeat" and closes itself when the check succeeds.
public partial class FaultDialog : Window
{
    private readonly Func<Task<bool>>? _retry;

    public FaultDialog(string text, Func<Task<bool>>? retry)
    {
        InitializeComponent();
        _retry = retry;
        Title = Translator.T(Locale.Ru, MessageKey.Fault_Title);
        MessageNotice.Text = text;
        CloseButton.Content = Translator.T(Locale.Ru, MessageKey.Action_Close);
        RetryButton.Content = Translator.T(Locale.Ru, MessageKey.Fault_Retry);
        RetryButton.Visibility = retry is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnRetry(object sender, RoutedEventArgs e)
    {
        RetryButton.IsEnabled = false;
        try
        {
            var restored = await _retry!();
            if (restored)
            {
                StatusNotice.Text = Translator.T(Locale.Ru, MessageKey.Fault_Restored);
                RetryButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                StatusNotice.Text = Translator.T(Locale.Ru, MessageKey.Fault_StillDown);
            }
        }
        finally
        {
            RetryButton.IsEnabled = true;
        }
    }
}
