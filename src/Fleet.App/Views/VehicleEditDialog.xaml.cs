using System.Windows;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;

namespace Fleet.App.Views;

public partial class VehicleEditDialog : Window
{
    public VehicleEditDialog(VehicleEditViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Title = Translator.T(Locale.Ru, model.IsNew ? MessageKey.VehicleEdit_NewTitle : MessageKey.VehicleEdit_EditTitle);
        Loaded += (_, _) => (model.CanEditIdentity ? NumberBox : MileageBox).FocusInput();
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (await ((VehicleEditViewModel)DataContext).Save())
        {
            DialogResult = true;
        }
    }
}
