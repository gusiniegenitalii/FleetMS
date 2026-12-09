using System.Windows;
using System.Windows.Controls;

namespace Fleet.App.Controls;

public partial class PageTitle : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(PageTitle), new PropertyMetadata(string.Empty));

    public PageTitle()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
