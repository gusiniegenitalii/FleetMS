using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Fleet.Presentation.I18n;

namespace Fleet.App.Controls;

public enum NoticeKind
{
    Info,
    Success,
    Error,
}

// The kind is written out in words and announced to screen readers; errors interrupt, the others wait.
public partial class Notice : UserControl
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(nameof(Kind), typeof(NoticeKind), typeof(Notice), new PropertyMetadata(NoticeKind.Info, (d, _) => ((Notice)d).Update()));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(Notice), new PropertyMetadata(string.Empty, (d, _) => ((Notice)d).Update()));

    public Notice()
    {
        InitializeComponent();
        Update();
    }

    public NoticeKind Kind
    {
        get => (NoticeKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private void Update()
    {
        Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        var (key, color) = Kind switch
        {
            NoticeKind.Success => (MessageKey.Notice_Success, Color.FromRgb(0x18, 0x79, 0x4E)),
            NoticeKind.Error => (MessageKey.Notice_Error, Color.FromRgb(0xB4, 0x23, 0x18)),
            _ => (MessageKey.Notice_Info, Color.FromRgb(0x0B, 0x5C, 0xAD)),
        };
        var label = Translator.T(Locale.Ru, key);
        Message.Text = label + ": " + Text;
        Frame.BorderBrush = new SolidColorBrush(color);
        AutomationProperties.SetName(this, Message.Text);
        AutomationProperties.SetLiveSetting(this, Kind == NoticeKind.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
    }
}
