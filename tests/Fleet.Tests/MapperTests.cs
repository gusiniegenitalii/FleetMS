using Fleet.Core;
using Fleet.Data;

namespace Fleet.Tests;

public class MapperTests
{
    [Fact]
    public void S0A_4_Roles_round_trip()
    {
        foreach (var role in Enum.GetValues<Role>())
        {
            Assert.Equal(role, Mapper.ToRole(Mapper.ToDb(role)));
        }

        Assert.Equal("mechanic", Mapper.ToDb(Role.Mechanic));
        Assert.Equal("admin", Mapper.ToDb(Role.Admin));
    }

    [Fact]
    public void S0A_4_Urgencies_round_trip()
    {
        foreach (var urgency in Enum.GetValues<Urgency>())
        {
            Assert.Equal(urgency, Mapper.ToUrgency(Mapper.ToDb(urgency)));
        }

        Assert.Equal("high", Mapper.ToDb(Urgency.High));
    }

    [Fact]
    public void S0A_4_Statuses_round_trip_with_the_stored_names()
    {
        foreach (var status in Enum.GetValues<RequestStatus>())
        {
            Assert.Equal(status, Mapper.ToStatus(Mapper.ToDb(status)));
        }

        Assert.Equal("needs_repair", Mapper.ToDb(RequestStatus.NeedsRepair));
        Assert.Equal("in_repair", Mapper.ToDb(RequestStatus.InRepair));
    }

    [Fact]
    public void S0A_4_Notification_kinds_round_trip_with_the_stored_names()
    {
        foreach (var kind in Enum.GetValues<NotificationKind>())
        {
            Assert.Equal(kind, Mapper.ToKind(Mapper.ToDb(kind)));
        }

        Assert.Equal("new_request", Mapper.ToDb(NotificationKind.NewRequest));
    }

    [Fact]
    public void S0A_4_Error_codes_round_trip_in_snake_case()
    {
        foreach (var code in Enum.GetValues<ErrorCode>())
        {
            Assert.Equal(code, Mapper.ToErrorCode(Mapper.ToDb(code)));
        }

        Assert.Equal("login_taken", Mapper.ToDb(ErrorCode.LoginTaken));
        Assert.Equal("last_admin", Mapper.ToDb(ErrorCode.LastAdmin));
        Assert.Equal("schema_newer", Mapper.ToDb(ErrorCode.SchemaNewer));
        Assert.Null(Mapper.ToErrorCodeOrNull(null));
    }

    [Fact]
    public void S0A_4_Unknown_values_throw_with_the_field_name()
    {
        Assert.Equal("role", Assert.Throws<MapperException>(() => Mapper.ToRole("root")).Field);
        Assert.Equal("urgency", Assert.Throws<MapperException>(() => Mapper.ToUrgency("urgent")).Field);
        Assert.Equal("status", Assert.Throws<MapperException>(() => Mapper.ToStatus("done")).Field);
        Assert.Equal("kind", Assert.Throws<MapperException>(() => Mapper.ToKind("other")).Field);
        Assert.Equal("error_code", Assert.Throws<MapperException>(() => Mapper.ToErrorCode("nope")).Field);
        Assert.Equal("from_status", Assert.Throws<MapperException>(() => Mapper.ToStatus("x", "from_status")).Field);
        Assert.Equal("done", Assert.Throws<MapperException>(() => Mapper.ToStatus("done")).Value);
    }

    [Fact]
    public void S0A_4_Null_and_empty_values_are_unknown()
    {
        Assert.Throws<MapperException>(() => Mapper.ToRole(null));
        Assert.Throws<MapperException>(() => Mapper.ToStatus(string.Empty));
    }

    [Fact]
    public void S0A_4_Undefined_enum_values_throw_on_write()
    {
        Assert.Throws<MapperException>(() => Mapper.ToDb((Role)9));
        Assert.Throws<MapperException>(() => Mapper.ToDb((RequestStatus)99));
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void S0A_4_Database_time_becomes_an_instant_with_zero_offset(DateTimeKind kind)
    {
        var stored = new DateTime(2026, 8, 2, 10, 15, 30, kind);
        var instant = Mapper.ToInstant(stored);
        Assert.Equal(TimeSpan.Zero, instant.Offset);
        Assert.Equal(new DateTimeOffset(2026, 8, 2, 10, 15, 30, TimeSpan.Zero), instant);
    }

    [Fact]
    public void S0A_4_Local_time_is_converted_to_the_same_moment()
    {
        var local = new DateTime(2026, 8, 2, 10, 15, 30, DateTimeKind.Local);
        var instant = Mapper.ToInstant(local);
        Assert.Equal(TimeSpan.Zero, instant.Offset);
        Assert.Equal(local.ToUniversalTime(), instant.UtcDateTime);
    }

    [Fact]
    public void S0A_4_Instant_with_an_offset_is_written_as_the_same_utc_moment()
    {
        var instant = new DateTimeOffset(2026, 8, 2, 17, 15, 0, TimeSpan.FromHours(7));
        var stored = Mapper.ToDb(instant);
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(new DateTime(2026, 8, 2, 10, 15, 0, DateTimeKind.Utc), stored);
        Assert.Equal(instant, Mapper.ToInstant(stored));
    }

    [Fact]
    public void S0A_4_Nullable_times_pass_null_through()
    {
        Assert.Null(Mapper.ToInstant((DateTime?)null));
        Assert.Null(Mapper.ToDb((Instant?)null));
    }

    [Theory]
    [InlineData("2026-08-02T10:15:00Z", "2026-08-02T10:15:00Z")]
    [InlineData("2026-08-02T17:15:00+07:00", "2026-08-02T10:15:00Z")]
    [InlineData("2026-08-02T10:15:00.5Z", "2026-08-02T10:15:00.5Z")]
    [InlineData("2026-01-01T00:00:00Z", "2026-01-01T00:00:00Z")]
    public void S0A_4_Iso_text_uses_utc_with_z(string input, string expected) =>
        Assert.Equal(expected, Mapper.ToIso(DateTimeOffset.Parse(input, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void S0A_4_Rows_map_to_application_types()
    {
        var created = new DateTime(2026, 8, 2, 10, 15, 0, DateTimeKind.Utc);
        var user = Mapper.ToUser(new UserEntity
        {
            Id = 5,
            Login = "boss",
            DisplayName = "Boss",
            Role = "admin",
            PasswordHash = "hash",
            IsActive = true,
            CreatedAt = created,
        });
        Assert.Equal(new User(5, "boss", "Boss", Role.Admin, true, new DateTimeOffset(created)), user);

        var change = Mapper.ToStatusChange(new StatusChangeEntity
        {
            Id = 1,
            RequestId = 2,
            FromStatus = null,
            ToStatus = "new",
            UserId = null,
            At = created,
        });
        Assert.Null(change.FromStatus);
        Assert.Equal(RequestStatus.New, change.ToStatus);

        var broken = Assert.Throws<MapperException>(() => Mapper.ToStatusChange(new StatusChangeEntity
        {
            ToStatus = "new",
            FromStatus = "bogus",
        }));
        Assert.Equal("from_status", broken.Field);
    }

    [Fact]
    public void S0A_4_Undefined_values_throw_on_write_for_every_enum()
    {
        Assert.Throws<MapperException>(() => Mapper.ToDb((Urgency)9));
        Assert.Throws<MapperException>(() => Mapper.ToDb((NotificationKind)9));
    }

    [Fact]
    public void S0A_4_Every_row_type_maps_to_its_application_type()
    {
        var at = new DateTime(2026, 8, 2, 10, 15, 0, DateTimeKind.Utc);
        var vehicle = Mapper.ToVehicle(new VehicleEntity
        {
            Id = 1,
            FleetNumber = "31",
            PlateNumber = "A1",
            Make = "Make",
            Model = "Model",
            MileageKm = 5,
            LastServiceOn = new DateOnly(2026, 8, 1),
            IsActive = true,
            CreatedAt = at,
        });
        Assert.Equal("31", vehicle.FleetNumber);
        Assert.Equal(5, vehicle.MileageKm);

        var category = Mapper.ToCategory(new CategoryEntity { Id = 2, Name = "Brakes", IsActive = false });
        Assert.False(category.IsActive);

        var request = Mapper.ToRequest(new RequestEntity
        {
            Id = 3,
            VehicleId = 1,
            CategoryId = 2,
            Description = "d",
            Urgency = "high",
            Status = "closed",
            ImportKey = "k",
            SourceRow = 2,
            CreatedAt = at,
            ImportedAt = at,
            UpdatedAt = at,
            ClosedAt = at,
        });
        Assert.Equal(Urgency.High, request.Urgency);
        Assert.Equal(RequestStatus.Closed, request.Status);
        Assert.NotNull(request.ClosedAt);

        var notification = Mapper.ToNotification(new NotificationEntity { Id = 4, UserId = 1, RequestId = 3, Kind = "stale", CreatedAt = at, ReadAt = at });
        Assert.Equal(NotificationKind.Stale, notification.Kind);
        Assert.NotNull(notification.ReadAt);

        var run = Mapper.ToImportRun(new ImportRunEntity { Id = 5, StartedAt = at, FinishedAt = at, RowsRead = 3, ErrorCode = "sheet_unavailable" });
        Assert.Equal(ErrorCode.SheetUnavailable, run.ErrorCode);
        Assert.Null(Mapper.ToImportRun(new ImportRunEntity { StartedAt = at, FinishedAt = at }).ErrorCode);

        var credentials = Mapper.ToCredentials(new UserEntity { Id = 6, Login = "a", DisplayName = "A", Role = "mechanic", PasswordHash = "h", CreatedAt = at });
        Assert.Equal("h", credentials.PasswordHash);
    }

    [Fact]
    public void S0A_4_Design_time_factory_builds_a_context_without_connecting()
    {
        using var context = new FleetDbContextDesignTimeFactory().CreateDbContext(Array.Empty<string>());
        Assert.NotNull(context.Users);
        Assert.NotNull(context.StatusChanges);
        Assert.NotNull(context.Notifications);
        Assert.NotNull(context.ImportRuns);
    }
}
