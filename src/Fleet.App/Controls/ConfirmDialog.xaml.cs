using System.Windows;
using Fleet.Presentation.I18n;

namespace Fleet.App.Controls;

// Cancel is the default button and Esc cancels, so a destructive action needs a deliberate click.
public partial class ConfirmDialog : Window
{
    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.Register(nameof(Message), typeof(string), typeof(ConfirmDialog), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ConfirmTextProperty =
        DependencyProperty.Register(nameof(ConfirmText), typeof(string), typeof(ConfirmDialog), new PropertyMetadata(string.Empty));

    public ConfirmDialog(string title, string message, string confirmText)
    {
        InitializeComponent();
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        CancelButton.Content = Translator.T(Locale.Ru, MessageKey.Dialog_Cancel);
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public string ConfirmText
    {
        get => (string)GetValue(ConfirmTextProperty);
        set => SetValue(ConfirmTextProperty, value);
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
