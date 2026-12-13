using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.UiTests.Harness;

namespace Fleet.UiTests;

public class MechanicFlowTests
{
    private const string Password = "correct horse battery";

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    private static async Task<long> Seed(TestDatabase db)
    {
        await using var store = await FleetStore.Open(db.ConnectionString());
        await store.CreateUser(new NewUser("mech", "Mechanic", Role.Mechanic), Passwords.Hash(Password), DateTimeOffset.UtcNow);
        var car = (await store.CreateVehicle(new VehicleInput("T-17", "A412BK142", "Kamaz", "5320", 1200, null), DateTimeOffset.UtcNow)).Value!;
        var category = (await store.CreateCategory("Brakes")).Value!;
        await store.InsertImported(new[] { new ImportedRequest("e2e-1", 2, car.Id, category.Id, "Noise when braking", Urgency.High, null, DateTimeOffset.UtcNow.AddHours(-2)) }, DateTimeOffset.UtcNow);
        return (await store.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Items.Single().Id;
    }

    private static void SelectTarget(Window main, string title) =>
        Ui.Find(main, "TargetStatusField").AsComboBox().Select(title);

    [Fact]
    public async Task S4_5_The_mechanic_takes_a_request_from_new_to_closed_in_the_window()
    {
        using var db = TestDatabase.Create();
        var id = await Seed(db);
        using var host = AppHost.Start(AppHost.SettingsJson(db.Settings(), TestDatabase.Password));
        var login = host.WaitWindow("LoginWindow");
        Ui.Type(login, "LoginField", "mech");
        Ui.Type(login, "PasswordField", Password);
        Ui.Click(login, "SignInButton");
        var main = host.WaitWindow("MainWindow");
        Ui.Find(main, "MainMenu").FindFirstDescendant(cf => cf.ByName(T(MessageKey.Menu_Requests)))!.Click();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "RequestsGrid").FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem)) is not null));
        Ui.Find(main, "RequestsGrid").FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem))!.Patterns.SelectionItem.Pattern.Select();
        Assert.True(Ui.WaitFor(() => Ui.Find(main, "RequestTitle").Name == Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", id))));

        var steps = new (RequestStatus To, string? Field, string? Text)[]
        {
            (RequestStatus.Accepted, null, null),
            (RequestStatus.Diagnosing, null, null),
            (RequestStatus.NeedsRepair, "DiagnosisField", "Worn brake pads"),
            (RequestStatus.InRepair, null, null),
            (RequestStatus.Checking, "WorkDoneField", "Pads replaced"),
            (RequestStatus.Closed, null, null),
        };
        var expectedRows = 1;
        foreach (var (to, field, text) in steps)
        {
            SelectTarget(main, T(Enum.Parse<MessageKey>("Status_" + to)));
            if (field is not null)
            {
                Ui.Type(main, field, text!);
            }

            Ui.Click(main, "ApplyStatusButton");
            expectedRows++;
            Assert.True(
                Ui.WaitFor(() => Ui.Find(main, "RequestHistory").FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem)).Length == expectedRows),
                "The status " + to + " did not reach the log.");
        }

        await using var check = await FleetStore.Open(db.ConnectionString());
        var closed = (await check.GetRequest(id))!;
        Assert.Equal(RequestStatus.Closed, closed.Request.Status);
        Assert.Equal("Worn brake pads", closed.Request.DiagnosisText);
        Assert.Equal("Pads replaced", closed.Request.WorkDoneText);
        Assert.NotNull(closed.Request.ClosedAt);
        Assert.Equal(7, closed.Changes.Count);
        Assert.True(Ui.WaitFor(() => main.FindFirstDescendant(cf => cf.ByAutomationId("ApplyStatusButton")) is null or { IsOffscreen: true }));
    }
}
