using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class AdminFlowTests
{
    private const string Password = "correct horse battery";

    private static async Task<AppHost> StartSignedInAdmin(TestDatabase db)
    {
        await using (var store = await FleetStore.Open(db.ConnectionString()))
        {
            await store.CreateUser(new Fleet.Core.NewUser("boss", "Boss", Fleet.Core.Role.Admin), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        }

        var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "boss");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        host.WaitWindow("MainWindow");
        return host;
    }

    private static void OpenVehicles(Window main)
    {
        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(Translator.T(Locale.Ru, MessageKey.Menu_Vehicles)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "VehiclesGrid").IsOffscreen == false));
    }

    private static void CreateVehicle(AppHost host, Window main, string number, string plate)
    {
        Ui.Click(main, "CreateVehicleButton");
        var dialog = host.WaitWindow("VehicleEditDialog");
        Ui.Type(dialog, "FleetNumberField", number);
        Ui.Type(dialog, "PlateField", plate);
        Ui.Type(dialog, "MakeField", "Kamaz");
        Ui.Type(dialog, "ModelField", "5320");
        Ui.Type(dialog, "MileageField", "1200");
        Ui.Click(dialog, "SaveButton");
        Assert.True(Ui.WaitFor(() => !host.HasWindow("VehicleEditDialog")));
    }

    private static void SelectFirstRow(Window main)
    {
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "VehiclesGrid").FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem)) is not null));
        var row = Ui.Find(main, "VehiclesGrid").FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem))!;
        row.Patterns.SelectionItem.Pattern.Select();
    }

    [Fact]
    public async Task S2_3_The_administrator_creates_a_vehicle_and_the_list_shows_it()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");
        OpenVehicles(main);

        CreateVehicle(host, main, "T-17", "A412BK142");

        Assert.True(Ui.WaitFor(() => Ui.Find(main, "VehiclesGrid").FindFirstDescendant(cf => cf.ByName("T-17")) is not null));
    }

    [Fact]
    public async Task S2_9_The_qr_dialog_opens_with_the_vehicle_caption()
    {
        using var db = TestDatabase.Create();
        using var host = await StartSignedInAdmin(db);
        var main = host.WaitWindow("MainWindow");
        OpenVehicles(main);
        CreateVehicle(host, main, "T-17", "A412BK142");
        SelectFirstRow(main);

        Ui.Click(main, "VehicleQrButton");

        var dialog = host.WaitWindow("VehicleQrDialog");
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Qr_Title), dialog.Title);
        Assert.Equal("T-17 | A412BK142 | Kamaz 5320", Ui.Find(dialog, "QrCaption").Name);
        Assert.False(string.IsNullOrWhiteSpace(Ui.Find(dialog, "QrImage").Name));
        foreach (var id in new[] { "SavePngButton", "PrintButton", "CloseButton" })
        {
            Assert.False(string.IsNullOrWhiteSpace(Ui.Find(dialog, id).Name), $"{id} has no accessible name.");
        }
    }
}
