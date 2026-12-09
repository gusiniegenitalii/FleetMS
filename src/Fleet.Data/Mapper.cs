using System.Globalization;
using System.Text;
using Fleet.Core;

namespace Fleet.Data;

public sealed class MapperException : Exception
{
    public MapperException(string field, string? value)
        : base($"Unknown value '{value}' in field '{field}'.")
    {
        Field = field;
        Value = value;
    }

    public string Field { get; }

    public string? Value { get; }
}

// The only place that converts enums and times between the database and the application.
public static class Mapper
{
    private static readonly Dictionary<string, ErrorCode> ErrorCodesByWire =
        Enum.GetValues<ErrorCode>().ToDictionary(ToDb);

    public static string ToDb(Role role) => role switch
    {
        Role.Mechanic => "mechanic",
        Role.Admin => "admin",
        _ => throw new MapperException("role", role.ToString()),
    };

    public static Role ToRole(string? value, string field = "role") => value switch
    {
        "mechanic" => Role.Mechanic,
        "admin" => Role.Admin,
        _ => throw new MapperException(field, value),
    };

    public static string ToDb(Urgency urgency) => urgency switch
    {
        Urgency.Low => "low",
        Urgency.Medium => "medium",
        Urgency.High => "high",
        _ => throw new MapperException("urgency", urgency.ToString()),
    };

    public static Urgency ToUrgency(string? value, string field = "urgency") => value switch
    {
        "low" => Urgency.Low,
        "medium" => Urgency.Medium,
        "high" => Urgency.High,
        _ => throw new MapperException(field, value),
    };

    public static string ToDb(RequestStatus status) => status switch
    {
        RequestStatus.New => "new",
        RequestStatus.Accepted => "accepted",
        RequestStatus.Diagnosing => "diagnosing",
        RequestStatus.NeedsRepair => "needs_repair",
        RequestStatus.InRepair => "in_repair",
        RequestStatus.Waiting => "waiting",
        RequestStatus.Checking => "checking",
        RequestStatus.Closed => "closed",
        RequestStatus.Rejected => "rejected",
        _ => throw new MapperException("status", status.ToString()),
    };

    public static RequestStatus ToStatus(string? value, string field = "status") => value switch
    {
        "new" => RequestStatus.New,
        "accepted" => RequestStatus.Accepted,
        "diagnosing" => RequestStatus.Diagnosing,
        "needs_repair" => RequestStatus.NeedsRepair,
        "in_repair" => RequestStatus.InRepair,
        "waiting" => RequestStatus.Waiting,
        "checking" => RequestStatus.Checking,
        "closed" => RequestStatus.Closed,
        "rejected" => RequestStatus.Rejected,
        _ => throw new MapperException(field, value),
    };

    public static string ToDb(NotificationKind kind) => kind switch
    {
        NotificationKind.NewRequest => "new_request",
        NotificationKind.Critical => "critical",
        NotificationKind.Stale => "stale",
        NotificationKind.Repeat => "repeat",
        _ => throw new MapperException("kind", kind.ToString()),
    };

    public static NotificationKind ToKind(string? value, string field = "kind") => value switch
    {
        "new_request" => NotificationKind.NewRequest,
        "critical" => NotificationKind.Critical,
        "stale" => NotificationKind.Stale,
        "repeat" => NotificationKind.Repeat,
        _ => throw new MapperException(field, value),
    };

    // Wire form of an error code: the enum name in snake_case, for example LoginTaken becomes login_taken.
    public static string ToDb(ErrorCode code)
    {
        var name = code.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(name[i]));
        }

        return builder.ToString();
    }

    public static ErrorCode ToErrorCode(string? value, string field = "error_code") =>
        value is not null && ErrorCodesByWire.TryGetValue(value, out var code)
            ? code
            : throw new MapperException(field, value);

    public static ErrorCode? ToErrorCodeOrNull(string? value, string field = "error_code") =>
        value is null ? null : ToErrorCode(value, field);

    public static Instant ToInstant(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    public static Instant? ToInstant(DateTime? value) => value is null ? null : ToInstant(value.Value);

    public static DateTime ToDb(Instant instant) => instant.UtcDateTime;

    public static DateTime? ToDb(Instant? instant) => instant?.UtcDateTime;

    // ISO 8601 with Z, for example 2026-08-02T10:15:00Z; a fraction appears only when there is one.
    public static string ToIso(Instant instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    public static User ToUser(UserEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new User(row.Id, row.Login, row.DisplayName, ToRole(row.Role), row.IsActive, ToInstant(row.CreatedAt));
    }

    public static UserCredentials ToCredentials(UserEntity row) => new(ToUser(row), row.PasswordHash);

    public static Vehicle ToVehicle(VehicleEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new Vehicle(
            row.Id, row.FleetNumber, row.PlateNumber, row.Make, row.Model, row.MileageKm, row.LastServiceOn,
            row.IsActive, ToInstant(row.CreatedAt));
    }

    public static Category ToCategory(CategoryEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new Category(row.Id, row.Name, row.IsActive);
    }

    public static Request ToRequest(RequestEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new Request(
            row.Id, row.VehicleId, row.CategoryId, row.Description, ToUrgency(row.Urgency), ToStatus(row.Status),
            row.DiagnosisText, row.WorkDoneText, row.PartsNote, row.RejectReason, row.AssignedUserId,
            row.AttachmentUrl, row.ImportKey, row.SourceRow, ToInstant(row.CreatedAt), ToInstant(row.ImportedAt),
            ToInstant(row.UpdatedAt), ToInstant(row.ClosedAt));
    }

    public static StatusChange ToStatusChange(StatusChangeEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new StatusChange(
            row.Id,
            row.RequestId,
            row.FromStatus is null ? null : ToStatus(row.FromStatus, "from_status"),
            ToStatus(row.ToStatus, "to_status"),
            row.UserId,
            ToInstant(row.At));
    }

    public static Notification ToNotification(NotificationEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new Notification(row.Id, row.UserId, row.RequestId, ToKind(row.Kind), ToInstant(row.CreatedAt), ToInstant(row.ReadAt));
    }

    public static ImportRun ToImportRun(ImportRunEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new ImportRun(
            row.Id, ToInstant(row.StartedAt), ToInstant(row.FinishedAt), row.UserId, row.RowsRead, row.Imported,
            row.Skipped, row.Failed, ToErrorCodeOrNull(row.ErrorCode), row.Log);
    }
}
