using System.Windows;
using System.Windows.Controls;

namespace Fleet.App.Controls;

public partial class LabeledTextBox : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(LabeledTextBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(LabeledTextBox), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty ErrorProperty =
        DependencyProperty.Register(nameof(Error), typeof(string), typeof(LabeledTextBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty MaxLengthProperty =
        DependencyProperty.Register(nameof(MaxLength), typeof(int), typeof(LabeledTextBox), new PropertyMetadata(0));

    public static readonly DependencyProperty IsRequiredProperty =
        DependencyProperty.Register(nameof(IsRequired), typeof(bool), typeof(LabeledTextBox), new PropertyMetadata(false));

    public static readonly DependencyProperty IsMultilineProperty =
        DependencyProperty.Register(nameof(IsMultiline), typeof(bool), typeof(LabeledTextBox), new PropertyMetadata(false, (d, e) => ((LabeledTextBox)d).ApplyMultiline((bool)e.NewValue)));

    public static readonly DependencyProperty AutomationIdProperty =
        DependencyProperty.Register(nameof(AutomationId), typeof(string), typeof(LabeledTextBox), new PropertyMetadata(string.Empty));

    public LabeledTextBox()
    {
        InitializeComponent();
    }

    public void FocusInput() => Input.Focus();

    // A long text: Enter starts a new line, the text wraps and the box grows to a few lines.
    public bool IsMultiline
    {
        get => (bool)GetValue(IsMultilineProperty);
        set => SetValue(IsMultilineProperty, value);
    }

    private void ApplyMultiline(bool multiline)
    {
        Input.AcceptsReturn = multiline;
        Input.TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Input.MinLines = multiline ? 3 : 1;
        Input.MaxLines = multiline ? 6 : int.MaxValue;
        Input.VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Error
    {
        get => (string)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    public int MaxLength
    {
        get => (int)GetValue(MaxLengthProperty);
        set => SetValue(MaxLengthProperty, value);
    }

    public bool IsRequired
    {
        get => (bool)GetValue(IsRequiredProperty);
        set => SetValue(IsRequiredProperty, value);
    }

    public string AutomationId
    {
        get => (string)GetValue(AutomationIdProperty);
        set => SetValue(AutomationIdProperty, value);
    }
}
