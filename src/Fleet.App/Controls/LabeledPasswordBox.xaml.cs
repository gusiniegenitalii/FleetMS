using System.Windows;
using System.Windows.Controls;

namespace Fleet.App.Controls;

// The password is never bound to a string property: the owner reads it with ReadPassword when it needs it.
public partial class LabeledPasswordBox : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(LabeledPasswordBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ErrorProperty =
        DependencyProperty.Register(nameof(Error), typeof(string), typeof(LabeledPasswordBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty AutomationIdProperty =
        DependencyProperty.Register(nameof(AutomationId), typeof(string), typeof(LabeledPasswordBox), new PropertyMetadata(string.Empty));

    public LabeledPasswordBox()
    {
        InitializeComponent();
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Error
    {
        get => (string)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    public string AutomationId
    {
        get => (string)GetValue(AutomationIdProperty);
        set => SetValue(AutomationIdProperty, value);
    }

    public void FocusInput() => Input.Focus();

    public string ReadPassword() => Input.Password;

    public void Clear() => Input.Clear();
}
