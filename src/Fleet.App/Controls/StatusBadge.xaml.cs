using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.App.Controls;

// The state is told by a text and a shape, not by the colour alone.
public partial class StatusBadge : UserControl
{
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(RequestStatus), typeof(StatusBadge), new PropertyMetadata(RequestStatus.New, (d, _) => ((StatusBadge)d).Update()));

    public StatusBadge()
    {
        InitializeComponent();
        Update();
    }

    public RequestStatus Status
    {
        get => (RequestStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private static string Glyph(RequestStatus status) => status switch
    {
        RequestStatus.Closed => "\u2713",
        RequestStatus.Rejected => "\u2715",
        RequestStatus.InRepair => "\u25B2",
        _ => "\u25CF",
    };

    private static SolidColorBrush Tone(RequestStatus status) => status switch
    {
        RequestStatus.Closed => new SolidColorBrush(Color.FromRgb(0x18, 0x79, 0x4E)),
        RequestStatus.Rejected => new SolidColorBrush(Color.FromRgb(0xB4, 0x23, 0x18)),
        _ => new SolidColorBrush(Color.FromRgb(0x0B, 0x5C, 0xAD)),
    };

    private void Update()
    {
        var name = Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Status_" + Status));
        Caption.Text = Glyph(Status) + " " + name;
        var tone = Tone(Status);
        Caption.Foreground = tone;
        Frame.BorderBrush = tone;
        AutomationProperties.SetName(this, name);
    }
}
