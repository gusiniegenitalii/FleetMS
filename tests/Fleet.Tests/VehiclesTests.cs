using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;
using QRCoder;

namespace Fleet.Tests;

public class VehiclesTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private const string Plate = "\u0410412\u0412\u041A142";

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;
        private int _counter;

        private Rig(StoreFixture db, FleetStore store, Session session)
        {
            _db = db;
            Store = store;
            Session = session;
            Dialogs = new FakeDialogs();
            Saver = new FakeFileSaver();
            Clock = new FakeClock(Start);
            Vehicles = new VehiclesViewModel(session, store, Clock, Dialogs);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public FakeDialogs Dialogs { get; }

        public FakeFileSaver Saver { get; }

        public FakeClock Clock { get; }

        public VehiclesViewModel Vehicles { get; }

        public static async Task<Rig> Create(Role? role = Role.Admin)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            if (role is { } value)
            {
                session.SignIn((await store.CreateUser(new NewUser("root", "Root", value), "hash", Start)).Value!);
            }

            return new Rig(db, store, session);
        }

        public async Task<Vehicle> Add(string fleet, string plate, string make = "Make", string model = "Model") =>
            (await Store.CreateVehicle(new VehicleInput(fleet, plate, make, model, null, null), Start)).Value!;

        // A vehicle that is valid except for the arguments that are given.
        public Task<CommandResult> Create(string? fleet = null, string? plate = null, string? make = "Make", string? model = "Model", string? mileage = null, string? date = null)
        {
            var n = ++_counter;
            return Vehicles.Create(fleet ?? $"F{n}", plate ?? $"P{n}", make, model, mileage, date);
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string Text(ErrorCode code) => Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + code));

    private static string Emoji(int count) => string.Concat(Enumerable.Repeat("\U0001F600", count));

    private static AppState State() => new() { Settings = Builders.ValidSettings() };

    [Fact]
    public async Task S2_1_The_list_is_in_natural_order_and_the_two_empty_states_have_different_texts()
    {
        await using var rig = await Rig.Create();
        await rig.Vehicles.Refresh();
        var emptyList = rig.Vehicles.EmptyText;
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Vehicles_EmptyList), emptyList);
        Assert.Empty(rig.Vehicles.Items);

        await rig.Add("31\u0410", "P1");
        await rig.Add("9", "P2");
        await rig.Add("31", "P3");
        await rig.Vehicles.Refresh();
        Assert.Equal(new[] { "9", "31", "31\u0410" }, rig.Vehicles.Items.Select(v => v.FleetNumber));
        Assert.Equal(string.Empty, rig.Vehicles.EmptyText);

        rig.Vehicles.Query = "no such vehicle";
        await rig.Vehicles.Refresh();
        Assert.Empty(rig.Vehicles.Items);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Vehicles_EmptySearch), rig.Vehicles.EmptyText);
        Assert.NotEqual(emptyList, rig.Vehicles.EmptyText);
    }

    [Theory]
    [InlineData("31", "31")]
    [InlineData("31 ", "31")]
    [InlineData("\u0432\u043E\u043B\u044C\u0432\u043E", "31")]
    [InlineData("\u0412\u041E\u041B\u042C\u0412\u041E", "31")]
    [InlineData("fh", "31")]
    [InlineData("\u0430 412 \u0432\u043A", "31")]
    [InlineData("\u0430412\u0432\u043a142", "31")]
    [InlineData("caf", "9")]
    [InlineData("CAFE\u0301", "9")]
    [InlineData("%", "10")]
    [InlineData("_", "10")]
    [InlineData("'", "10")]
    [InlineData(";", "10")]
    [InlineData("\\", "10")]
    public async Task S2_2_Search_finds_by_number_plate_make_and_model_and_takes_special_characters_literally(string query, string expectedFleetNumber)
    {
        await using var rig = await Rig.Create();
        await rig.Add("31", Plate, "\u0412\u043E\u043B\u044C\u0432\u043E", "FH");
        await rig.Add("9", "B2", "Caf\u00E9", "Model");
        await rig.Add("10", "C3", "50%_off", "M'x;\\y");
        rig.Vehicles.Query = query;

        await rig.Vehicles.Refresh();

        Assert.Equal(expectedFleetNumber, Assert.Single(rig.Vehicles.Items).FleetNumber);
    }

    [Fact]
    public async Task S2_2_A_blank_or_huge_query_does_not_fail()
    {
        await using var rig = await Rig.Create();
        await rig.Add("31", "A1");
        await rig.Add("9", "B2");

        rig.Vehicles.Query = "   ";
        await rig.Vehicles.Refresh();
        Assert.Equal(2, rig.Vehicles.Items.Count);

        rig.Vehicles.Query = new string('x', 10000);
        Assert.True((await rig.Vehicles.Refresh()).Ok);
        Assert.Empty(rig.Vehicles.Items);
    }

    [Fact]
    public async Task S2_3_An_administrator_creates_a_vehicle_and_the_list_shows_it()
    {
        await using var rig = await Rig.Create();

        var result = await rig.Vehicles.Create(" 31 ", "a 123 bc", " Make ", " Model ", " 1000 ", "2026-08-01");

        Assert.True(result.Ok);
        var vehicle = Assert.Single(rig.Vehicles.Items);
        Assert.Equal("31", vehicle.FleetNumber);
        Assert.Equal("A123BC", vehicle.PlateNumber);
        Assert.Equal(1000, vehicle.MileageKm);
        Assert.Equal(new DateOnly(2026, 8, 1), vehicle.LastServiceOn);
        Assert.Equal(string.Empty, rig.Vehicles.ErrorText);
    }

    [Fact]
    public async Task S2_3_The_edit_dialog_creates_a_vehicle_and_edits_one()
    {
        await using var rig = await Rig.Create();
        var create = new VehicleEditViewModel(rig.Vehicles, rig.Session, rig.Clock, null)
        {
            FleetNumber = "31",
            Plate = "A1",
            Make = "Make",
            Model = "Model",
            Mileage = "10",
            LastService = "2026-08-01",
        };
        Assert.True(create.IsNew);
        Assert.True(create.CanEditIdentity);

        Assert.True(await create.Save());

        var vehicle = Assert.Single(rig.Vehicles.Items);
        var edit = new VehicleEditViewModel(rig.Vehicles, rig.Session, rig.Clock, vehicle);
        Assert.False(edit.IsNew);
        Assert.Equal("31", edit.FleetNumber);
        Assert.Equal("10", edit.Mileage);
        Assert.Equal("2026-08-01", edit.LastService);
        edit.Make = "Volvo";
        edit.Mileage = string.Empty;
        edit.LastService = string.Empty;
        Assert.True(await edit.Save());
        var saved = (await rig.Store.GetVehicle(vehicle.Id))!;
        Assert.Equal("Volvo", saved.Make);
        Assert.Null(saved.MileageKm);
        Assert.Null(saved.LastServiceOn);
    }

    [Fact]
    public async Task S2_4_A_repeated_number_or_plate_is_refused_and_the_typed_values_stay()
    {
        await using var rig = await Rig.Create();
        Assert.True((await rig.Vehicles.Create("A1", "\u0430 412 \u0432\u043A 142", "Make", "Model", null, null)).Ok);

        var number = await rig.Vehicles.Create("a1", "X2", "Make", "Model", null, null);
        var plate = await rig.Vehicles.Create("B2", Plate, "Make", "Model", null, null);

        Assert.Equal(ErrorCode.FleetNumberTaken, number.Error);
        Assert.Equal(ErrorCode.PlateTaken, plate.Error);
        Assert.Equal(Text(ErrorCode.PlateTaken), rig.Vehicles.ErrorText);
        Assert.Single(await rig.Store.ListVehicles(true));

        var dialog = new VehicleEditViewModel(rig.Vehicles, rig.Session, rig.Clock, null)
        {
            FleetNumber = "A1",
            Plate = "Z9",
            Make = "Make",
            Model = "Model",
        };
        Assert.False(await dialog.Save());
        Assert.Equal(Text(ErrorCode.FleetNumberTaken), dialog.FleetNumberError);
        Assert.Equal("A1", dialog.FleetNumber);
        Assert.Equal("Z9", dialog.Plate);

        dialog.FleetNumber = "A2";
        dialog.Plate = Plate;
        Assert.False(await dialog.Save());
        Assert.Equal(Text(ErrorCode.PlateTaken), dialog.PlateError);
        Assert.Equal(string.Empty, dialog.FleetNumberError);
    }

    [Fact]
    public async Task S2_5_Text_fields_pass_at_the_limit_and_fail_one_over()
    {
        await using var rig = await Rig.Create();

        Assert.True((await rig.Create(fleet: Emoji(10))).Ok);
        Assert.Equal(ErrorCode.FleetNumberTooLong, (await rig.Create(fleet: Emoji(11))).Error);
        Assert.True((await rig.Create(plate: new string('A', 15))).Ok);
        Assert.Equal(ErrorCode.PlateTooLong, (await rig.Create(plate: new string('A', 16))).Error);
        Assert.True((await rig.Create(make: Emoji(50))).Ok);
        Assert.Equal(ErrorCode.MakeTooLong, (await rig.Create(make: Emoji(51))).Error);
        Assert.True((await rig.Create(model: Emoji(50))).Ok);
        Assert.Equal(ErrorCode.ModelTooLong, (await rig.Create(model: Emoji(51))).Error);
        Assert.Equal(4, rig.Vehicles.Items.Count);
    }

    [Fact]
    public async Task S2_5_Required_fields_mileage_and_date_follow_the_rules()
    {
        await using var rig = await Rig.Create();

        Assert.Equal(ErrorCode.FleetNumberRequired, (await rig.Vehicles.Create(" ", "A1", "m", "m", null, null)).Error);
        Assert.Equal(ErrorCode.PlateRequired, (await rig.Vehicles.Create("1", "", "m", "m", null, null)).Error);
        Assert.Equal(ErrorCode.MakeRequired, (await rig.Create(make: " ")).Error);
        Assert.Equal(ErrorCode.ModelRequired, (await rig.Create(model: null)).Error);
        foreach (var bad in new[] { "-1", "10000000", "abc" })
        {
            Assert.Equal(ErrorCode.MileageInvalid, (await rig.Create(mileage: bad)).Error);
        }

        Assert.True((await rig.Create(mileage: "0")).Ok);
        Assert.True((await rig.Create(mileage: "9999999")).Ok);
        Assert.True((await rig.Create(date: "2026-08-03")).Ok);
        Assert.Equal(ErrorCode.DateInvalid, (await rig.Create(date: "2026-08-04")).Error);
        Assert.Equal(ErrorCode.DateInvalid, (await rig.Create(date: "02.08.2026")).Error);
        Assert.Equal(3, rig.Vehicles.Items.Count);
    }

    [Fact]
    public async Task S2_5_The_edit_dialog_reports_each_invalid_field_next_to_its_input()
    {
        await using var rig = await Rig.Create();
        var dialog = new VehicleEditViewModel(rig.Vehicles, rig.Session, rig.Clock, null)
        {
            FleetNumber = Emoji(11),
            Plate = string.Empty,
            Make = new string('x', 51),
            Model = " ",
            Mileage = "abc",
            LastService = "2026-08-04",
        };

        Assert.False(await dialog.Save());

        Assert.Equal(Text(ErrorCode.FleetNumberTooLong), dialog.FleetNumberError);
        Assert.Equal(Text(ErrorCode.PlateRequired), dialog.PlateError);
        Assert.Equal(Text(ErrorCode.MakeTooLong), dialog.MakeError);
        Assert.Equal(Text(ErrorCode.ModelRequired), dialog.ModelError);
        Assert.Equal(Text(ErrorCode.MileageInvalid), dialog.MileageError);
        Assert.Equal(Text(ErrorCode.DateInvalid), dialog.DateError);
        Assert.Empty(await rig.Store.ListVehicles(true));
    }

    [Fact]
    public async Task S2_6_A_mechanic_changes_only_the_mileage_and_the_service_date()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var mine = await rig.Add("31", "P1", "Volvo", "FH");
        var other = await rig.Add("9", "P2");

        Assert.Equal(CommandResult.Ignored, await rig.Vehicles.Update(mine.Id, "HACK", "P9", "Hacked", "Hacked", "5", null));
        Assert.Equal(CommandResult.Ignored, await rig.Create());
        Assert.True((await rig.Vehicles.UpdateUsage(mine.Id, "500", "2026-08-01")).Ok);

        var saved = (await rig.Store.GetVehicle(mine.Id))!;
        Assert.Equal(("31", "P1", "Volvo", "FH"), (saved.FleetNumber, saved.PlateNumber, saved.Make, saved.Model));
        Assert.Equal(500, saved.MileageKm);
        Assert.Equal(new DateOnly(2026, 8, 1), saved.LastServiceOn);
        Assert.Equal(other, await rig.Store.GetVehicle(other.Id));
        Assert.Equal(2, (await rig.Store.ListVehicles(true)).Count);
    }

    [Fact]
    public async Task S2_6_The_mechanic_dialog_does_not_send_the_identity_fields()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var vehicle = await rig.Add("31", "P1", "Volvo", "FH");
        var dialog = new VehicleEditViewModel(rig.Vehicles, rig.Session, rig.Clock, vehicle);
        Assert.False(dialog.CanEditIdentity);

        dialog.FleetNumber = "HACK";
        dialog.Make = string.Empty;
        dialog.Mileage = "700";

        Assert.True(await dialog.Save());

        var saved = (await rig.Store.GetVehicle(vehicle.Id))!;
        Assert.Equal("31", saved.FleetNumber);
        Assert.Equal("Volvo", saved.Make);
        Assert.Equal(700, saved.MileageKm);
        Assert.Equal(string.Empty, dialog.MakeError);
    }

    [Fact]
    public async Task S2_6_Usage_updates_check_their_values_and_the_vehicle_exists()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var vehicle = await rig.Add("31", "P1");

        Assert.Equal(ErrorCode.MileageInvalid, (await rig.Vehicles.UpdateUsage(vehicle.Id, "-1", null)).Error);
        Assert.Equal(ErrorCode.DateInvalid, (await rig.Vehicles.UpdateUsage(vehicle.Id, null, "2030-01-01")).Error);
        Assert.Equal(CommandResult.Ignored, await rig.Vehicles.UpdateUsage(999, "5", null));
        Assert.Null((await rig.Store.GetVehicle(vehicle.Id))!.MileageKm);
        Assert.True(rig.Vehicles.CanEditUsage);
        Assert.False(rig.Vehicles.CanManage);
    }

    [Fact]
    public async Task S2_7_Deactivation_asks_first_and_repeating_it_gives_the_same_result()
    {
        await using var rig = await Rig.Create();
        var vehicle = await rig.Add("31", "P1");
        await rig.Add("9", "P2");

        rig.Dialogs.Answer = false;
        Assert.Equal(CommandResult.Ignored, await rig.Vehicles.SetActive(vehicle, false));
        Assert.True((await rig.Store.GetVehicle(vehicle.Id))!.IsActive);
        Assert.Contains("31", rig.Dialogs.Asked[0], StringComparison.Ordinal);

        rig.Dialogs.Answer = true;
        Assert.True((await rig.Vehicles.SetActive(vehicle, false)).Ok);
        Assert.True((await rig.Vehicles.SetActive(vehicle, false)).Ok);
        Assert.False((await rig.Store.GetVehicle(vehicle.Id))!.IsActive);
        Assert.Equal(new[] { "9" }, rig.Vehicles.Items.Select(v => v.FleetNumber));

        rig.Vehicles.ShowInactive = true;
        await rig.Vehicles.Refresh();
        Assert.Equal(new[] { "9", "31" }, rig.Vehicles.Items.Select(v => v.FleetNumber));

        Assert.True((await rig.Vehicles.SetActive(vehicle, true)).Ok);
        Assert.True((await rig.Store.GetVehicle(vehicle.Id))!.IsActive);
        Assert.Equal(CommandResult.Ignored, await rig.Vehicles.SetActive(new Vehicle(999, "X", "X", "X", "X", null, null, true, Start), false));
    }

    [Fact]
    public async Task S2_9_The_qr_dialog_holds_a_large_png_of_the_form_link_and_a_caption()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var vehicle = await rig.Add("31 A", Plate, "Volvo", "FH");

        var qr = new VehicleQrViewModel(rig.Session, State(), rig.Saver, vehicle);

        var expectedUrl = FormLink.Build(Builders.ValidSettings().FormUrlTemplate, "31 A").Value!;
        Assert.Equal(expectedUrl, qr.Url);
        // An independent render of the expected address: the picture carries exactly that text.
        using var generator = new QRCodeGenerator();
        using var expectedData = generator.CreateQrCode(expectedUrl, QRCodeGenerator.ECCLevel.Q);
        var modules = expectedData.ModuleMatrix.Count;
        Assert.Equal(new PngByteQRCode(expectedData).GetGraphic(Math.Max(10, (400 + modules - 1) / modules)), qr.Png);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, qr.Png.Take(4));
        Assert.True(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(qr.Png.AsSpan(16)) >= 300);
        Assert.True(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(qr.Png.AsSpan(20)) >= 300);
        foreach (var part in new[] { "31 A", Plate, "Volvo", "FH" })
        {
            Assert.Contains(part, qr.Caption, StringComparison.Ordinal);
        }

        Assert.Equal(string.Empty, qr.ErrorText);
    }

    [Theory]
    [InlineData(Role.Mechanic)]
    [InlineData(Role.Admin)]
    public async Task S2_9_Saving_the_png_is_open_to_both_roles_and_a_cancelled_dialog_writes_nothing(Role role)
    {
        await using var rig = await Rig.Create(role);
        var vehicle = await rig.Add("31/A", "P1");
        var qr = new VehicleQrViewModel(rig.Session, State(), rig.Saver, vehicle);

        Assert.True(qr.CanSave);
        Assert.Equal("qr-31_A.png", qr.FileName);
        Assert.True(qr.Print().Ok);
        Assert.Equal(FileSaveResult.Saved, await qr.SavePng());
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Qr_Saved), qr.StatusText);
        var (name, _, content) = Assert.Single(rig.Saver.Saved);
        Assert.Equal("qr-31_A.png", name);
        Assert.Equal(qr.Png, content);

        rig.Saver.Answer = FileSaveResult.Cancelled;
        Assert.Equal(FileSaveResult.Cancelled, await qr.SavePng());
        Assert.Equal(string.Empty, qr.StatusText);
        Assert.Single(rig.Saver.Saved);

        rig.Saver.Answer = FileSaveResult.Failed;
        Assert.Equal(FileSaveResult.Failed, await qr.SavePng());
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Qr_SaveFailed), qr.StatusText);
    }

    [Fact]
    public async Task S2_9_Without_a_session_or_without_a_valid_template_there_is_nothing_to_save()
    {
        await using var rig = await Rig.Create(role: null);
        var vehicle = await rig.Add("31", "P1");

        var signedOut = new VehicleQrViewModel(rig.Session, State(), rig.Saver, vehicle);
        Assert.False(signedOut.CanSave);
        Assert.Equal(CommandResult.Ignored, signedOut.Print());
        Assert.Null(await signedOut.SavePng());

        rig.Session.SignIn(new User(1, "mech", "Mech", Role.Mechanic, true, Start));
        var broken = new VehicleQrViewModel(rig.Session, new AppState(), rig.Saver, vehicle);
        Assert.False(broken.CanSave);
        Assert.Equal(CommandResult.Ignored, broken.Print());
        Assert.Empty(broken.Png);
        Assert.Equal(Text(ErrorCode.SettingsInvalid), broken.ErrorText);
        Assert.Null(await broken.SavePng());
        Assert.Empty(rig.Saver.Saved);
    }

    [Fact]
    public async Task S2_11_A_mechanic_cannot_create_a_vehicle_but_both_roles_open_the_list()
    {
        await using var mechanic = await Rig.Create(Role.Mechanic);
        await mechanic.Add("31", "P1");

        Assert.Equal(CommandResult.Ignored, await mechanic.Create());
        Assert.Equal(CommandResult.Ignored, await mechanic.Vehicles.SetActive(new Vehicle(1, "31", "P1", "m", "m", null, null, true, Start), false));
        Assert.True((await mechanic.Vehicles.Refresh()).Ok);
        Assert.Single(mechanic.Vehicles.Items);
        Assert.Single(await mechanic.Store.ListVehicles(true));

        await using var admin = await Rig.Create(Role.Admin);
        await admin.Add("31", "P1");
        Assert.True((await admin.Vehicles.Refresh()).Ok);
        Assert.Single(admin.Vehicles.Items);
        Assert.True(admin.Vehicles.CanManage);
    }

    [Fact]
    public async Task S2_11_A_signed_out_session_opens_nothing()
    {
        await using var rig = await Rig.Create(role: null);

        Assert.Equal(CommandResult.Ignored, await rig.Vehicles.Refresh());
        Assert.Equal(CommandResult.Ignored, await rig.Create());
    }
}
