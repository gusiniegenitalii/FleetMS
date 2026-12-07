using Fleet.Core;

namespace Fleet.Tests;

public class ValidationTests
{
    private static readonly DateOnly Today = new(2026, 8, 2);
    private const string Emoji = "\U0001F600";

    private static string Repeat(string unit, int count) => string.Concat(Enumerable.Repeat(unit, count));

    private static void AssertError<T>(ErrorCode expected, Result<T> result)
    {
        Assert.False(result.IsOk);
        Assert.Equal(expected, result.Error!.Value);
    }

    private static T AssertOk<T>(Result<T> result)
    {
        Assert.True(result.IsOk);
        return result.Value!;
    }

    private static Result<VehicleInput> Vehicle(
        string? number = "31",
        string? plate = "A1",
        string? make = "Make",
        string? model = "Model",
        string? mileage = null,
        string? date = null) =>
        Validation.Vehicle(number, plate, make, model, mileage, date, Today);

    [Theory]
    [InlineData(null, "x", ErrorCode.LoginRequired)]
    [InlineData("", "x", ErrorCode.LoginRequired)]
    [InlineData("   ", "x", ErrorCode.LoginRequired)]
    [InlineData("a", null, ErrorCode.PasswordRequired)]
    [InlineData("a", "", ErrorCode.PasswordRequired)]
    [InlineData("a", "   ", ErrorCode.PasswordRequired)]
    public void S0A_6_Login_requires_both_fields(string? login, string? password, ErrorCode expected) =>
        AssertError(expected, Validation.Login(login, password));

    [Fact]
    public void S0A_6_Login_trims_the_login_and_keeps_the_password_as_typed()
    {
        var input = AssertOk(Validation.Login("  user  ", " p w "));
        Assert.Equal("user", input.Login);
        Assert.Equal(" p w ", input.Password);
    }

    [Theory]
    [InlineData("ab", false)]
    [InlineData("abc", true)]
    [InlineData("a.b_c-9", true)]
    [InlineData("ab cd", false)]
    [InlineData("ab!", false)]
    [InlineData("\u0430\u0431\u0432", false)]
    public void S0A_6_NewUser_checks_login_format(string login, bool valid)
    {
        var result = Validation.NewUser(login, "Name", Role.Mechanic);
        Assert.Equal(valid, result.IsOk);
        if (!valid)
        {
            Assert.Equal(ErrorCode.LoginInvalid, result.Error!.Value);
        }
    }

    [Fact]
    public void S0A_6_NewUser_login_length_limits()
    {
        Assert.True(Validation.NewUser(Repeat("a", 32), "Name", Role.Admin).IsOk);
        AssertError(ErrorCode.LoginInvalid, Validation.NewUser(Repeat("a", 33), "Name", Role.Admin));
    }

    [Fact]
    public void S0A_6_NewUser_folds_the_login()
    {
        var user = AssertOk(Validation.NewUser("  ADMIN.One ", " Boss ", Role.Admin));
        Assert.Equal("admin.one", user.Login);
        Assert.Equal("Boss", user.DisplayName);
        Assert.Equal(Role.Admin, user.Role);
    }

    [Fact]
    public void S0A_6_NewUser_display_name_limit_counts_code_points()
    {
        Assert.True(Validation.NewUser("abc", Repeat(Emoji, 100), Role.Mechanic).IsOk);
        AssertError(ErrorCode.DisplayNameTooLong, Validation.NewUser("abc", Repeat(Emoji, 101), Role.Mechanic));
        Assert.True(Validation.NewUser("abc", Repeat("x", 100), Role.Mechanic).IsOk);
        AssertError(ErrorCode.DisplayNameTooLong, Validation.NewUser("abc", Repeat("x", 101), Role.Mechanic));
    }

    [Fact]
    public void S0A_6_NewUser_reports_errors_in_fixed_order()
    {
        AssertError(ErrorCode.LoginRequired, Validation.NewUser(null, null, null));
        AssertError(ErrorCode.LoginInvalid, Validation.NewUser("ab", null, null));
        AssertError(ErrorCode.DisplayNameRequired, Validation.NewUser("abc", "  ", null));
        AssertError(ErrorCode.DisplayNameTooLong, Validation.NewUser("abc", Repeat("x", 101), null));
        AssertError(ErrorCode.RoleInvalid, Validation.NewUser("abc", "Name", null));
        AssertError(ErrorCode.RoleInvalid, Validation.NewUser("abc", "Name", (Role)7));
    }

    [Theory]
    [InlineData(null, ErrorCode.PasswordRequired)]
    [InlineData("", ErrorCode.PasswordRequired)]
    [InlineData("            ", ErrorCode.PasswordRequired)]
    public void S0A_6_Password_requires_a_value(string? password, ErrorCode expected) =>
        AssertError(expected, Validation.Password(password));

    [Fact]
    public void S0A_6_Password_length_limits_count_code_points()
    {
        AssertError(ErrorCode.PasswordTooShort, Validation.Password(Repeat("x", 11)));
        Assert.True(Validation.Password(Repeat("x", 12)).IsOk);
        Assert.True(Validation.Password(Repeat("x", 128)).IsOk);
        AssertError(ErrorCode.PasswordTooLong, Validation.Password(Repeat("x", 129)));
        Assert.True(Validation.Password(Repeat(Emoji, 12)).IsOk);
        AssertError(ErrorCode.PasswordTooShort, Validation.Password(Repeat(Emoji, 6)));
        AssertError(ErrorCode.PasswordTooLong, Validation.Password(Repeat(Emoji, 129)));
    }

    [Fact]
    public void S0A_6_Password_is_not_trimmed()
    {
        var password = "  " + Repeat("x", 10) + "  ";
        Assert.Equal(password, AssertOk(Validation.Password(password)));
    }

    [Fact]
    public void S0A_6_Vehicle_accepts_valid_input_and_normalizes_it()
    {
        var vehicle = AssertOk(Vehicle(" 31 ", "\u0430 412 \u0432\u043A 142", " Make ", " Model ", " 1200 ", " 2026-08-01 "));
        Assert.Equal("31", vehicle.FleetNumber);
        Assert.Equal("\u0410412\u0412\u041A142", vehicle.PlateNumber);
        Assert.Equal("Make", vehicle.Make);
        Assert.Equal("Model", vehicle.Model);
        Assert.Equal(1200, vehicle.MileageKm);
        Assert.Equal(new DateOnly(2026, 8, 1), vehicle.LastServiceOn);
    }

    [Fact]
    public void S0A_6_Vehicle_optional_fields_become_null_when_blank()
    {
        var vehicle = AssertOk(Vehicle(mileage: "  ", date: ""));
        Assert.Null(vehicle.MileageKm);
        Assert.Null(vehicle.LastServiceOn);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void S0A_6_Vehicle_requires_every_mandatory_field(string? blank)
    {
        AssertError(ErrorCode.FleetNumberRequired, Vehicle(number: blank));
        AssertError(ErrorCode.PlateRequired, Vehicle(plate: blank));
        AssertError(ErrorCode.MakeRequired, Vehicle(make: blank));
        AssertError(ErrorCode.ModelRequired, Vehicle(model: blank));
    }

    [Fact]
    public void S0A_6_Vehicle_length_limits_count_code_points()
    {
        Assert.True(Vehicle(number: Repeat(Emoji, 10)).IsOk);
        AssertError(ErrorCode.FleetNumberTooLong, Vehicle(number: Repeat(Emoji, 11)));
        Assert.True(Vehicle(plate: Repeat("A", 15)).IsOk);
        AssertError(ErrorCode.PlateTooLong, Vehicle(plate: Repeat("A", 16)));
        Assert.True(Vehicle(plate: Repeat("A ", 15)).IsOk);
        Assert.True(Vehicle(make: Repeat(Emoji, 50)).IsOk);
        AssertError(ErrorCode.MakeTooLong, Vehicle(make: Repeat(Emoji, 51)));
        Assert.True(Vehicle(model: Repeat("x", 50)).IsOk);
        AssertError(ErrorCode.ModelTooLong, Vehicle(model: Repeat("x", 51)));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("9999999", true)]
    [InlineData("10000000", false)]
    [InlineData("-1", false)]
    [InlineData("+5", false)]
    [InlineData("1.5", false)]
    [InlineData("1 000", false)]
    [InlineData("abc", false)]
    [InlineData("99999999999", false)]
    public void S0A_6_Vehicle_mileage_is_an_integer_in_range(string mileage, bool valid)
    {
        var result = Vehicle(mileage: mileage);
        Assert.Equal(valid, result.IsOk);
        if (!valid)
        {
            Assert.Equal(ErrorCode.MileageInvalid, result.Error!.Value);
        }
    }

    [Theory]
    [InlineData("2026-08-02", true)]
    [InlineData("2026-08-03", true)]
    [InlineData("2026-08-04", false)]
    [InlineData("02.08.2026", false)]
    [InlineData("2026-02-30", false)]
    [InlineData("2026-8-2", false)]
    [InlineData("nonsense", false)]
    public void S0A_6_Vehicle_service_date_is_iso_and_not_after_tomorrow(string date, bool valid)
    {
        var result = Vehicle(date: date);
        Assert.Equal(valid, result.IsOk);
        if (!valid)
        {
            Assert.Equal(ErrorCode.DateInvalid, result.Error!.Value);
        }
    }

    [Fact]
    public void S0A_6_Vehicle_reports_errors_in_fixed_order()
    {
        AssertError(ErrorCode.FleetNumberRequired, Vehicle(number: "", plate: "", make: "", model: "", mileage: "x", date: "x"));
        AssertError(ErrorCode.PlateRequired, Vehicle(plate: "", make: "", model: "", mileage: "x", date: "x"));
        AssertError(ErrorCode.MakeRequired, Vehicle(make: "", model: "", mileage: "x", date: "x"));
        AssertError(ErrorCode.ModelRequired, Vehicle(model: "", mileage: "x", date: "x"));
        AssertError(ErrorCode.MileageInvalid, Vehicle(mileage: "x", date: "x"));
        AssertError(ErrorCode.DateInvalid, Vehicle(date: "x"));
    }

    [Fact]
    public void S0A_6_CategoryName_checks_presence_and_limit()
    {
        AssertError(ErrorCode.CategoryNameRequired, Validation.CategoryName(null));
        AssertError(ErrorCode.CategoryNameRequired, Validation.CategoryName("   "));
        Assert.Equal("Brakes", AssertOk(Validation.CategoryName(" Brakes ")));
        Assert.True(Validation.CategoryName(Repeat(Emoji, 50)).IsOk);
        AssertError(ErrorCode.CategoryNameTooLong, Validation.CategoryName(Repeat(Emoji, 51)));
    }

    [Fact]
    public void S0A_6_StatusForm_rejects_missing_and_unknown_targets()
    {
        AssertError(ErrorCode.StatusInvalid, Validation.StatusForm(RequestStatus.New, null, null, null, null, null));
        AssertError(ErrorCode.StatusInvalid, Validation.StatusForm(RequestStatus.New, (RequestStatus)99, null, null, null, null));
    }

    [Theory]
    [InlineData(RequestStatus.Closed, RequestStatus.New)]
    [InlineData(RequestStatus.Rejected, RequestStatus.Accepted)]
    [InlineData(RequestStatus.New, RequestStatus.Closed)]
    [InlineData(RequestStatus.New, RequestStatus.New)]
    public void S0A_6_StatusForm_rejects_forbidden_transitions(RequestStatus from, RequestStatus to) =>
        AssertError(ErrorCode.TransitionNotAllowed, Validation.StatusForm(from, to, "d", "w", null, "r"));

    [Fact]
    public void S0A_6_StatusForm_requires_text_by_target()
    {
        AssertError(ErrorCode.DiagnosisRequired, Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, "  ", null, null, null));
        AssertError(ErrorCode.WorkRequired, Validation.StatusForm(RequestStatus.InRepair, RequestStatus.Checking, null, " ", null, null));
        AssertError(ErrorCode.RejectReasonRequired, Validation.StatusForm(RequestStatus.New, RequestStatus.Rejected, null, null, null, ""));
        Assert.True(Validation.StatusForm(RequestStatus.New, RequestStatus.Accepted, null, null, null, null).IsOk);
    }

    [Fact]
    public void S0A_6_StatusForm_length_limits_on_the_boundary()
    {
        AssertError(ErrorCode.DiagnosisTooLong, Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, Repeat("x", 2001), null, null, null));
        Assert.True(Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, Repeat(Emoji, 2000), null, null, null).IsOk);
        AssertError(ErrorCode.WorkTooLong, Validation.StatusForm(RequestStatus.InRepair, RequestStatus.Checking, null, Repeat("x", 2001), null, null));
        Assert.True(Validation.StatusForm(RequestStatus.InRepair, RequestStatus.Checking, null, Repeat("x", 2000), null, null).IsOk);
        AssertError(ErrorCode.PartsTooLong, Validation.StatusForm(RequestStatus.New, RequestStatus.Accepted, null, null, Repeat("x", 501), null));
        Assert.True(Validation.StatusForm(RequestStatus.New, RequestStatus.Accepted, null, null, Repeat("x", 500), null).IsOk);
        AssertError(ErrorCode.RejectReasonTooLong, Validation.StatusForm(RequestStatus.New, RequestStatus.Rejected, null, null, null, Repeat("x", 501)));
        Assert.True(Validation.StatusForm(RequestStatus.New, RequestStatus.Rejected, null, null, null, Repeat("x", 500)).IsOk);
    }

    [Fact]
    public void S0A_6_StatusForm_checks_required_text_before_lengths()
    {
        AssertError(
            ErrorCode.DiagnosisRequired,
            Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, null, Repeat("x", 2001), Repeat("x", 501), null));
        AssertError(
            ErrorCode.WorkTooLong,
            Validation.StatusForm(RequestStatus.New, RequestStatus.Accepted, null, Repeat("x", 2001), Repeat("x", 501), null));
    }

    [Fact]
    public void S0A_6_StatusForm_normalizes_line_breaks_before_counting()
    {
        var form = AssertOk(Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, Repeat("\r\n", 1999) + "x", null, null, null));
        Assert.Equal(Repeat("\n", 1999) + "x", form.DiagnosisText);
        AssertError(ErrorCode.DiagnosisTooLong, Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, Repeat("\r\n", 2000) + "x", null, null, null));
        var lone = AssertOk(Validation.StatusForm(RequestStatus.New, RequestStatus.Accepted, null, null, "a\rb", null));
        Assert.Equal("a\nb", lone.PartsNote);
    }

    [Fact]
    public void S0A_6_StatusForm_keeps_edge_spaces_and_turns_blank_text_into_null()
    {
        var form = AssertOk(Validation.StatusForm(RequestStatus.Diagnosing, RequestStatus.NeedsRepair, " x ", "  ", "", null));
        Assert.Equal(" x ", form.DiagnosisText);
        Assert.Null(form.WorkDoneText);
        Assert.Null(form.PartsNote);
        Assert.Null(form.RejectReason);
        Assert.Equal(RequestStatus.NeedsRepair, form.To);
    }
}
