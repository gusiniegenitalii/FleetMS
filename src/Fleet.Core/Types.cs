global using Instant = System.DateTimeOffset;

namespace Fleet.Core;

public enum Role { Mechanic, Admin }
public enum Urgency { Low, Medium, High }
public enum RequestStatus { New, Accepted, Diagnosing, NeedsRepair, InRepair, Waiting, Checking, Closed, Rejected }
public enum NotificationKind { NewRequest, Critical, Stale, Repeat }
public enum VehicleState { Ok, Attention, InRepair }

public sealed record User(long Id, string Login, string DisplayName, Role Role, bool IsActive, Instant CreatedAt);
public sealed record UserCredentials(User User, string PasswordHash);
public sealed record Vehicle(long Id, string FleetNumber, string PlateNumber, string Make, string Model,
    int? MileageKm, DateOnly? LastServiceOn, bool IsActive, Instant CreatedAt);
public sealed record Category(long Id, string Name, bool IsActive);
public sealed record Request(long Id, long VehicleId, long CategoryId, string Description, Urgency Urgency,
    RequestStatus Status, string? DiagnosisText, string? WorkDoneText, string? PartsNote, string? RejectReason,
    long? AssignedUserId, string? AttachmentUrl, string ImportKey, int SourceRow,
    Instant CreatedAt, Instant ImportedAt, Instant UpdatedAt, Instant? ClosedAt);
public sealed record StatusChange(long Id, long RequestId, RequestStatus? FromStatus, RequestStatus ToStatus,
    long? UserId, Instant At);
public sealed record Notification(long Id, long UserId, long RequestId, NotificationKind Kind,
    Instant CreatedAt, Instant? ReadAt);
public sealed record ImportRun(long Id, Instant StartedAt, Instant FinishedAt, long? UserId, int RowsRead,
    int Imported, int Skipped, int Failed, ErrorCode? ErrorCode, string? Log);

public sealed record NewUser(string Login, string DisplayName, Role Role);
public sealed record VehicleInput(string FleetNumber, string PlateNumber, string Make, string Model,
    int? MileageKm, DateOnly? LastServiceOn);
public sealed record LoginInput(string Login, string Password);
public sealed record StatusForm(RequestStatus To, string? DiagnosisText, string? WorkDoneText, string? PartsNote,
    string? RejectReason);
public sealed record StatusChangeInput(long UserId, RequestStatus To, string? DiagnosisText,
    string? WorkDoneText, string? PartsNote, string? RejectReason);

public sealed record SheetRow(int RowNumber, double? TimestampSerial, string? Vehicle, string? Category,
    string? Description, string? Urgency, string? AttachmentUrl);
public sealed record ImportedRequest(string ImportKey, int SourceRow, long VehicleId, long CategoryId,
    string Description, Urgency Urgency, string? AttachmentUrl, Instant ReportedAt);
public sealed record RowIssue(int RowNumber, ErrorCode Code);
public sealed record ImportSummary(int RowsRead, int Imported, int Skipped, int Failed, ErrorCode? Error,
    IReadOnlyList<RowIssue> Issues);
public sealed record InsertResult(int Inserted, int Skipped);
public sealed record ImportRunInput(Instant StartedAt, Instant FinishedAt, long? UserId, int RowsRead,
    int Imported, int Skipped, int Failed, ErrorCode? ErrorCode, string? Log);

public sealed record RequestRow(long Id, string FleetNumber, string PlateNumber, string Make, string Model,
    string CategoryName, Urgency Urgency, RequestStatus Status, Instant CreatedAt);
public sealed record RequestDetails(Request Request, Vehicle Vehicle, Category Category,
    IReadOnlyList<StatusChange> Changes, string? AssignedDisplayName);
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageCount, int Total);
public sealed record VehicleCard(Vehicle Vehicle, VehicleState State, IReadOnlyList<RequestRow> Open,
    IReadOnlyList<HistoryRow> LastFinished, IReadOnlyList<RepeatInfo> Repeating);
public sealed record RepeatInfo(long CategoryId, string CategoryName, int Count);
public sealed record HistoryRow(long RequestId, long VehicleId, string FleetNumber, string PlateNumber,
    string CategoryName, string Description, RequestStatus Status, Instant CreatedAt, Instant? ClosedAt);
public sealed record AnalyticsInput(IReadOnlyList<Vehicle> Vehicles, IReadOnlyList<Request> Requests,
    IReadOnlyList<StatusChange> Changes, IReadOnlyList<Category> Categories);

public sealed record RequestFilter(RequestStatus[]? Statuses, bool OpenOnly, Urgency? Urgency, long? CategoryId,
    string? Query, int PageNumber);
public sealed record HistoryFilter(long? VehicleId, long? CategoryId, int? PeriodDays, bool FinishedOnly, int PageNumber);

public sealed record DatabaseSettings(string Host, int Port, string Name, string User, string PasswordProtected);
public sealed record SheetHeaderNames(string Timestamp, string Vehicle, string Category, string Description,
    string Urgency, string Attachment);
public sealed record SheetSettings(string SpreadsheetId, string TabName, string ServiceAccountKeyPath,
    string TimeZone, SheetHeaderNames Headers);
public sealed record AppSettings(DatabaseSettings Database, SheetSettings Sheet, string FormUrlTemplate,
    int ImportAutoMinutes, int StaleHours, string DisplayTimeZone);
public sealed record SettingsIssue(string Field, ErrorCode Code);
