using System.Windows;
using System.Windows.Controls;
using Fleet.Core;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class CategoriesView : UserControl
{
    public CategoriesView()
    {
        InitializeComponent();
        NameColumn.Header = Translator.T(Locale.Ru, MessageKey.Field_CategoryName);
        ActiveColumn.Header = Translator.T(Locale.Ru, MessageKey.Users_ColumnActive);
    }

    private CategoriesViewModel Model => (CategoriesViewModel)DataContext;

    private Category? Selected => Grid.SelectedItem as Category;

    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if ((await Model.Create(NameBox.Text)).Ok)
        {
            NameBox.Text = string.Empty;
        }
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        if (Selected is { } category && (await Model.Rename(category.Id, NameBox.Text)).Ok)
        {
            NameBox.Text = string.Empty;
        }
    }

    private async void OnActivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } category)
        {
            await Model.SetActive(category.Id, true);
        }
    }

    private async void OnDeactivate(object sender, RoutedEventArgs e)
    {
        if (Selected is { } category)
        {
            await Model.SetActive(category.Id, false);
        }
    }
}
