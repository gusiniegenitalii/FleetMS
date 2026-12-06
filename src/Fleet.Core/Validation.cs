using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Fleet.Core;

public static class Validation
{
    private const int MinPasswordLength = 12;
    private const int MaxPasswordLength = 128;
    private const int MaxDisplayNameLength = 100;
    private const int MaxFleetNumberLength = 10;
    private const int MaxPlateLength = 15;
    private const int MaxMakeModelLength = 50;
    private const int MaxMileage = 9_999_999;
    private const int MaxCategoryNameLength = 50;
    private const int MaxDiagnosisLength = 2000;
    private const int MaxWorkLength = 2000;
    private const int MaxPartsLength = 500;
    private const int MaxRejectReasonLength = 500;

    public static Result<LoginInput> Login(string? login, string? password)
    {
        if (IsBlank(login))
        {
            return Fail<LoginInput>(ErrorCode.LoginRequired);
        }

        if (IsBlank(password))
        {
            return Fail<LoginInput>(ErrorCode.PasswordRequired);
        }

        return Ok(new LoginInput(login.Trim(), password));
    }

    public static Result<NewUser> NewUser(string? login, string? displayName, Role? role)
    {
        if (IsBlank(login))
        {
            return Fail<NewUser>(ErrorCode.LoginRequired);
        }

        var key = Text.Fold(login.Trim());
        if (!IsValidLoginKey(key))
        {
            return Fail<NewUser>(ErrorCode.LoginInvalid);
        }

        if (IsBlank(displayName))
        {
            return Fail<NewUser>(ErrorCode.DisplayNameRequired);
        }

        var name = Line(displayName);
        if (Length(name) > MaxDisplayNameLength)
        {
            return Fail<NewUser>(ErrorCode.DisplayNameTooLong);
        }

        if (role is null || !Enum.IsDefined(role.Value))
        {
            return Fail<NewUser>(ErrorCode.RoleInvalid);
        }

        return Ok(new NewUser(key, name, role.Value));
    }

    public static Result<string> Password(string? password)
    {
        if (IsBlank(password))
        {
            return Fail<string>(ErrorCode.PasswordRequired);
        }

        var length = Length(password);
        if (length < MinPasswordLength)
        {
            return Fail<string>(ErrorCode.PasswordTooShort);
        }

        return length > MaxPasswordLength ? Fail<string>(ErrorCode.PasswordTooLong) : Ok(password);
    }

    public static Result<VehicleInput> Vehicle(
        string? fleetNumber,
        string? plate,
        string? make,
        string? model,
        string? mileage,
        string? lastServiceOn,
        DateOnly todayUtc)
    {
        if (IsBlank(fleetNumber))
        {
            return Fail<VehicleInput>(ErrorCode.FleetNumberRequired);
        }

        var number = Line(fleetNumber);
        if (Length(number) > MaxFleetNumberLength)
        {
            return Fail<VehicleInput>(ErrorCode.FleetNumberTooLong);
        }

        if (IsBlank(plate))
        {
            return Fail<VehicleInput>(ErrorCode.PlateRequired);
        }

        var normalizedPlate = Text.NormalizePlate(plate);
        if (Length(normalizedPlate) > MaxPlateLength)
        {
            return Fail<VehicleInput>(ErrorCode.PlateTooLong);
        }

        if (IsBlank(make))
        {
            return Fail<VehicleInput>(ErrorCode.MakeRequired);
        }

        var makeText = Line(make);
        if (Length(makeText) > MaxMakeModelLength)
        {
            return Fail<VehicleInput>(ErrorCode.MakeTooLong);
        }

        if (IsBlank(model))
        {
            return Fail<VehicleInput>(ErrorCode.ModelRequired);
        }

        var modelText = Line(model);
        if (Length(modelText) > MaxMakeModelLength)
        {
            return Fail<VehicleInput>(ErrorCode.ModelTooLong);
        }

        int? mileageKm = null;
        if (!IsBlank(mileage))
        {
            if (!int.TryParse(mileage.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var km) || km > MaxMileage)
            {
                return Fail<VehicleInput>(ErrorCode.MileageInvalid);
            }

            mileageKm = km;
        }

        DateOnly? serviceDate = null;
        if (!IsBlank(lastServiceOn))
        {
            if (!DateOnly.TryParseExact(lastServiceOn.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || date.DayNumber > todayUtc.DayNumber + 1)
            {
                return Fail<VehicleInput>(ErrorCode.DateInvalid);
            }

            serviceDate = date;
        }

        return Ok(new VehicleInput(number, normalizedPlate, makeText, modelText, mileageKm, serviceDate));
    }

    public static Result<string> CategoryName(string? name)
    {
        if (IsBlank(name))
        {
            return Fail<string>(ErrorCode.CategoryNameRequired);
        }

        var text = Line(name);
        return Length(text) > MaxCategoryNameLength ? Fail<string>(ErrorCode.CategoryNameTooLong) : Ok(text);
    }

    public static Result<StatusForm> StatusForm(
        RequestStatus current,
        RequestStatus? to,
        string? diagnosis,
        string? work,
        string? parts,
        string? reject)
    {
        if (to is null || !Enum.IsDefined(to.Value))
        {
            return Fail<StatusForm>(ErrorCode.StatusInvalid);
        }

        var target = to.Value;
        if (!StatusRules.IsAllowed(current, target))
        {
            return Fail<StatusForm>(ErrorCode.TransitionNotAllowed);
        }

        var diagnosisText = FreeText(diagnosis);
        var workText = FreeText(work);
        var partsText = FreeText(parts);
        var rejectText = FreeText(reject);

        if (target == RequestStatus.NeedsRepair && diagnosisText is null)
        {
            return Fail<StatusForm>(ErrorCode.DiagnosisRequired);
        }

        if (target == RequestStatus.Checking && workText is null)
        {
            return Fail<StatusForm>(ErrorCode.WorkRequired);
        }

        if (target == RequestStatus.Rejected && rejectText is null)
        {
            return Fail<StatusForm>(ErrorCode.RejectReasonRequired);
        }

        if (diagnosisText is not null && Length(diagnosisText) > MaxDiagnosisLength)
        {
            return Fail<StatusForm>(ErrorCode.DiagnosisTooLong);
        }

        if (workText is not null && Length(workText) > MaxWorkLength)
        {
            return Fail<StatusForm>(ErrorCode.WorkTooLong);
        }

        if (partsText is not null && Length(partsText) > MaxPartsLength)
        {
            return Fail<StatusForm>(ErrorCode.PartsTooLong);
        }

        if (rejectText is not null && Length(rejectText) > MaxRejectReasonLength)
        {
            return Fail<StatusForm>(ErrorCode.RejectReasonTooLong);
        }

        return Ok(new StatusForm(target, diagnosisText, workText, partsText, rejectText));
    }

    private static bool IsBlank([NotNullWhen(false)] string? value) => string.IsNullOrWhiteSpace(value);

    private static string NormalizeNewlines(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    // Single-line fields: newlines normalized, edges trimmed.
    private static string Line(string value) => NormalizeNewlines(value).Trim();

    // Free text keeps its edge spaces, but whitespace-only text is empty.
    private static string? FreeText(string? value) => IsBlank(value) ? null : NormalizeNewlines(value);

    private static int Length(string value)
    {
        var count = 0;
        foreach (var unused in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    private static bool IsValidLoginKey(string key)
    {
        if (key.Length is < 3 or > 32)
        {
            return false;
        }

        foreach (var ch in key)
        {
            if (!(ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static Result<T> Ok<T>(T value) => new(value, null);

    private static Result<T> Fail<T>(ErrorCode code) => new(default, code);
}
