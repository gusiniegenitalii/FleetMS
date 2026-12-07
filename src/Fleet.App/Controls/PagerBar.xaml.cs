using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fleet.Presentation.I18n;

namespace Fleet.App.Controls;

public partial class PagerBar : UserControl
{
    public static readonly DependencyProperty PageNumberProperty =
        DependencyProperty.Register(nameof(PageNumber), typeof(int), typeof(PagerBar), new PropertyMetadata(1, (d, _) => ((PagerBar)d).Update()));

    public static readonly DependencyProperty PageCountProperty =
        DependencyProperty.Register(nameof(PageCount), typeof(int), typeof(PagerBar), new PropertyMetadata(1, (d, _) => ((PagerBar)d).Update()));

    public static readonly DependencyProperty PreviousCommandProperty =
        DependencyProperty.Register(nameof(PreviousCommand), typeof(ICommand), typeof(PagerBar), new PropertyMetadata(null));

    public static readonly DependencyProperty NextCommandProperty =
        DependencyProperty.Register(nameof(NextCommand), typeof(ICommand), typeof(PagerBar), new PropertyMetadata(null));

    public PagerBar()
    {
        InitializeComponent();
        Previous.Content = Translator.T(Locale.Ru, MessageKey.Pager_Previous);
        Next.Content = Translator.T(Locale.Ru, MessageKey.Pager_Next);
        Update();
    }

    public int PageNumber
    {
        get => (int)GetValue(PageNumberProperty);
        set => SetValue(PageNumberProperty, value);
    }

    public int PageCount
    {
        get => (int)GetValue(PageCountProperty);
        set => SetValue(PageCountProperty, value);
    }

    public ICommand? PreviousCommand
    {
        get => (ICommand?)GetValue(PreviousCommandProperty);
        set => SetValue(PreviousCommandProperty, value);
    }

    public ICommand? NextCommand
    {
        get => (ICommand?)GetValue(NextCommandProperty);
        set => SetValue(NextCommandProperty, value);
    }

    private void Update() =>
        PageText.Text = Translator.T(Locale.Ru, MessageKey.Pager_Page, ("page", PageNumber), ("count", PageCount));
}
