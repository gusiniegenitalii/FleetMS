using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class VehicleQrDialog : Window
{
    public VehicleQrDialog(VehicleQrViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        if (model.Png.Length > 0)
        {
            using var stream = new MemoryStream(model.Png);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            QrImage.Source = image;
        }
    }

    private async void OnSave(object sender, RoutedEventArgs e) => await ((VehicleQrViewModel)DataContext).SavePng();

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (!((VehicleQrViewModel)DataContext).Print().Ok)
        {
            return;
        }

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() == true)
        {
            dialog.PrintVisual(PrintArea, ((VehicleQrViewModel)DataContext).Caption);
        }
    }
}
