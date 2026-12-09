namespace Fleet.Data;

// Row classes of the tables. Enums are stored as text, times as UTC; Mapper is the only place that converts them.

public sealed class UserEntity
{
    public long Id { get; set; }

    public string Login { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }
}

public sealed class VehicleEntity
{
    public long Id { get; set; }

    public string FleetNumber { get; set; } = string.Empty;

    public string PlateNumber { get; set; } = string.Empty;

    public string Make { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public int? MileageKm { get; set; }

    public DateOnly? LastServiceOn { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }
}

public sealed class CategoryEntity
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}

public sealed class RequestEntity
{
    public long Id { get; set; }

    public long VehicleId { get; set; }

    public long CategoryId { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Urgency { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string? DiagnosisText { get; set; }

    public string? WorkDoneText { get; set; }

    public string? PartsNote { get; set; }

    public string? RejectReason { get; set; }

    public long? AssignedUserId { get; set; }

    public string? AttachmentUrl { get; set; }

    public string ImportKey { get; set; } = string.Empty;

    public int SourceRow { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ImportedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? ClosedAt { get; set; }
}

public sealed class StatusChangeEntity
{
    public long Id { get; set; }

    public long RequestId { get; set; }

    public string? FromStatus { get; set; }

    public string ToStatus { get; set; } = string.Empty;

    public long? UserId { get; set; }

    public DateTime At { get; set; }
}

public sealed class NotificationEntity
{
    public long Id { get; set; }

    public long UserId { get; set; }

    public long RequestId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? ReadAt { get; set; }
}

public sealed class ImportRunEntity
{
    public long Id { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime FinishedAt { get; set; }

    public long? UserId { get; set; }

    public int RowsRead { get; set; }

    public int Imported { get; set; }

    public int Skipped { get; set; }

    public int Failed { get; set; }

    public string? ErrorCode { get; set; }

    public string? Log { get; set; }
}
