namespace Fleet.Core;

public enum ErrorCode
{
    LoginRequired, PasswordRequired, LoginFailed, LoginInvalid, LoginTaken, LoginThrottled,
    DisplayNameRequired, DisplayNameTooLong, RoleInvalid, PasswordTooShort, PasswordTooLong, LastAdmin,
    FleetNumberRequired, FleetNumberTooLong, FleetNumberTaken, PlateRequired, PlateTooLong, PlateTaken,
    MakeRequired, MakeTooLong, ModelRequired, ModelTooLong, MileageInvalid, DateInvalid,
    CategoryNameRequired, CategoryNameTooLong, CategoryTaken,
    StatusInvalid, TransitionNotAllowed, DiagnosisRequired, DiagnosisTooLong, WorkRequired, WorkTooLong,
    PartsTooLong, RejectReasonRequired, RejectReasonTooLong,
    TimestampInvalid, VehicleUnknown, VehicleInactive, CategoryUnknown, UrgencyUnknown, DescriptionRequired, LinkDropped,
    SheetHeadersInvalid, SheetUnavailable, SheetAccessDenied, DatabaseUnavailable, DatabaseAccessDenied, SchemaNewer,
    SettingsInvalid, ExportTooLarge
}

public readonly record struct Result<T>(T? Value, ErrorCode? Error)
{
    public bool IsOk => Error is null;
}
