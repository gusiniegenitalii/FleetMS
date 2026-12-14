using Fleet.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fleet.Data;

public enum StoreStatus { Ok, NotFound, Conflict }

public sealed record StoreResult<T>(StoreStatus Status, T? Value, ErrorCode? Code);

public sealed class FleetStoreException : Exception
{
    public FleetStoreException(ErrorCode code, string message, Exception? inner = null)
        : base(message, inner) => Code = code;

    public ErrorCode Code { get; }
}

public interface IFleetStore : IAsyncDisposable
{
    // users
    Task<IReadOnlyList<User>> ListUsers();

    Task<int> CountUsers();

    Task<User?> GetUser(long id);

    Task<UserCredentials?> FindCredentials(string loginKey);

    Task<StoreResult<User>> CreateUser(NewUser input, string passwordHash, Instant now);

    Task<StoreResult<User>> UpdateUser(long id, string displayName, Role role);

    Task<StoreResult<User>> SetUserActive(long id, bool active);

    Task<StoreResult<User>> SetPasswordHash(long id, string passwordHash);

    // vehicles and categories
    Task<IReadOnlyList<Vehicle>> ListVehicles(bool includeInactive);

    Task<Vehicle?> GetVehicle(long id);

    Task<StoreResult<Vehicle>> CreateVehicle(VehicleInput input, Instant now);

    Task<StoreResult<Vehicle>> UpdateVehicle(long id, VehicleInput input);

    Task<StoreResult<Vehicle>> UpdateVehicleUsage(long id, int? mileageKm, DateOnly? lastServiceOn);

    Task<StoreResult<Vehicle>> SetVehicleActive(long id, bool active);

    Task<IReadOnlyList<Category>> ListCategories(bool includeInactive);

    Task<Category?> GetCategory(long id);

    Task<StoreResult<Category>> CreateCategory(string name);

    Task<StoreResult<Category>> RenameCategory(long id, string name);

    Task<StoreResult<Category>> SetCategoryActive(long id, bool active);

    // import
    Task<InsertResult> InsertImported(IReadOnlyList<ImportedRequest> rows, Instant now);

    Task RecordImportRun(ImportRunInput run);

    Task<IReadOnlyList<ImportRun>> ListImportRuns(int limit);

    // requests
    Task<Page<RequestRow>> ListRequests(RequestFilter filter);

    Task<RequestDetails?> GetRequest(long id);

    Task<StoreResult<RequestDetails>> ChangeStatus(long id, StatusChangeInput input, Instant now);

    Task<VehicleCard?> GetVehicleCard(long vehicleId, Instant now);

    Task<Page<HistoryRow>> ListHistory(HistoryFilter filter, Instant now);

    // Returns at most limit rows; a caller that must detect "too many" asks for one row more than its cap.
    Task<IReadOnlyList<HistoryRow>> ExportHistory(HistoryFilter filter, Instant now, int limit);

    // notifications
    Task<Page<Notification>> ListNotifications(long userId, int pageNumber);

    Task<int> CountUnread(long userId);

    Task<StoreResult<Notification>> MarkRead(long userId, long id, Instant now);

    Task MarkAllRead(long userId, Instant now);

    Task<int> ScanStale(Instant now, int staleHours);

    // analytics and service
    Task<AnalyticsInput> LoadAnalyticsInput(Instant periodStart, Instant periodEnd);

    Task<int> SchemaVersion();

    Task<bool> Ping();
}

public sealed class FleetStore : IFleetStore
{
    private const long LockKey = 0x466C656574L;
    private const int PageSize = 20;
    private const int MaxQueryLength = 100;

    private readonly string _connectionString;
    private readonly DbContextOptions<FleetDbContext> _options;

    private FleetStore(string connectionString, DbContextOptions<FleetDbContext> options)
    {
        _connectionString = connectionString;
        _options = options;
    }

    // Opens the store and applies migrations under an advisory lock. A database that is newer than the
    // application does not open: the error names the unknown migration.
    public static async Task<FleetStore> Open(string connectionString, string? schema = null)
    {
        var store = new FleetStore(connectionString, FleetDbContext.BuildOptions(connectionString, schema));
        try
        {
            await store.Migrate();
        }
        catch
        {
            await store.DisposeAsync();
            throw;
        }

        return store;
    }

    public ValueTask DisposeAsync()
    {
        using var connection = new NpgsqlConnection(_connectionString);
        NpgsqlConnection.ClearPool(connection);
        return ValueTask.CompletedTask;
    }

    // ---- users

    public Task<IReadOnlyList<User>> ListUsers() => Read<IReadOnlyList<User>>(async c =>
        (await c.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync()).Select(Mapper.ToUser).ToList());

    public Task<int> CountUsers() => Read(c => c.Users.CountAsync());

    public Task<User?> GetUser(long id) => Read(async c =>
    {
        var row = await c.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        return row is null ? null : Mapper.ToUser(row);
    });

    public Task<UserCredentials?> FindCredentials(string loginKey) => Read(async c =>
    {
        var row = await c.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Login == loginKey);
        return row is null ? null : Mapper.ToCredentials(row);
    });

    public Task<StoreResult<User>> CreateUser(NewUser input, string passwordHash, Instant now)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Write(async c =>
        {
            var key = Text.Fold(input.Login);
            if (await c.Users.AnyAsync(u => u.Login == key))
            {
                return Conflict<User>(ErrorCode.LoginTaken);
            }

            var row = new UserEntity
            {
                Login = key,
                DisplayName = input.DisplayName,
                Role = Mapper.ToDb(input.Role),
                PasswordHash = passwordHash,
                IsActive = true,
                CreatedAt = Mapper.ToDb(now),
            };
            c.Users.Add(row);
            await c.SaveChangesAsync();
            return Ok(Mapper.ToUser(row));
        });
    }

    public Task<StoreResult<User>> UpdateUser(long id, string displayName, Role role) => Write(async c =>
    {
        var row = await c.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (row is null)
        {
            return NotFound<User>();
        }

        var newRole = Mapper.ToDb(role);
        if (newRole != "admin" && await IsLastActiveAdmin(c, row))
        {
            return Conflict<User>(ErrorCode.LastAdmin);
        }

        row.DisplayName = displayName;
        row.Role = newRole;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToUser(row));
    });

    public Task<StoreResult<User>> SetUserActive(long id, bool active) => Write(async c =>
    {
        var row = await c.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (row is null)
        {
            return NotFound<User>();
        }

        if (!active && await IsLastActiveAdmin(c, row))
        {
            return Conflict<User>(ErrorCode.LastAdmin);
        }

        row.IsActive = active;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToUser(row));
    });

    public Task<StoreResult<User>> SetPasswordHash(long id, string passwordHash) => Write(async c =>
    {
        var row = await c.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (row is null)
        {
            return NotFound<User>();
        }

        row.PasswordHash = passwordHash;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToUser(row));
    });

    // ---- vehicles and categories

    public Task<IReadOnlyList<Vehicle>> ListVehicles(bool includeInactive) => Read<IReadOnlyList<Vehicle>>(async c =>
    {
        var rows = await c.Vehicles.AsNoTracking().Where(v => includeInactive || v.IsActive).ToListAsync();
        return rows
            .OrderBy(v => v.FleetNumber, Comparer<string>.Create(Text.NaturalCompare))
            .ThenBy(v => v.Id)
            .Select(Mapper.ToVehicle)
            .ToList();
    });

    public Task<Vehicle?> GetVehicle(long id) => Read(async c =>
    {
        var row = await c.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);
        return row is null ? null : Mapper.ToVehicle(row);
    });

    public Task<StoreResult<Vehicle>> CreateVehicle(VehicleInput input, Instant now)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Write(async c =>
        {
            var conflict = await VehicleConflict(c, input, -1);
            if (conflict is not null)
            {
                return Conflict<Vehicle>(conflict.Value);
            }

            var row = new VehicleEntity
            {
                FleetNumber = input.FleetNumber,
                PlateNumber = Text.NormalizePlate(input.PlateNumber),
                Make = input.Make,
                Model = input.Model,
                MileageKm = input.MileageKm,
                LastServiceOn = input.LastServiceOn,
                IsActive = true,
                CreatedAt = Mapper.ToDb(now),
            };
            c.Vehicles.Add(row);
            await c.SaveChangesAsync();
            return Ok(Mapper.ToVehicle(row));
        });
    }

    public Task<StoreResult<Vehicle>> UpdateVehicle(long id, VehicleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Write(async c =>
        {
            var row = await c.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
            if (row is null)
            {
                return NotFound<Vehicle>();
            }

            var conflict = await VehicleConflict(c, input, id);
            if (conflict is not null)
            {
                return Conflict<Vehicle>(conflict.Value);
            }

            row.FleetNumber = input.FleetNumber;
            row.PlateNumber = Text.NormalizePlate(input.PlateNumber);
            row.Make = input.Make;
            row.Model = input.Model;
            row.MileageKm = input.MileageKm;
            row.LastServiceOn = input.LastServiceOn;
            await c.SaveChangesAsync();
            return Ok(Mapper.ToVehicle(row));
        });
    }

    public Task<StoreResult<Vehicle>> UpdateVehicleUsage(long id, int? mileageKm, DateOnly? lastServiceOn) => Write(async c =>
    {
        var row = await c.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (row is null)
        {
            return NotFound<Vehicle>();
        }

        row.MileageKm = mileageKm;
        row.LastServiceOn = lastServiceOn;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToVehicle(row));
    });

    public Task<StoreResult<Vehicle>> SetVehicleActive(long id, bool active) => Write(async c =>
    {
        var row = await c.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (row is null)
        {
            return NotFound<Vehicle>();
        }

        row.IsActive = active;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToVehicle(row));
    });

    public Task<IReadOnlyList<Category>> ListCategories(bool includeInactive) => Read<IReadOnlyList<Category>>(async c =>
    {
        var rows = await c.Categories.AsNoTracking().Where(k => includeInactive || k.IsActive).ToListAsync();
        return rows
            .OrderBy(k => Text.Fold(k.Name), StringComparer.Ordinal)
            .ThenBy(k => k.Id)
            .Select(Mapper.ToCategory)
            .ToList();
    });

    public Task<Category?> GetCategory(long id) => Read(async c =>
    {
        var row = await c.Categories.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id);
        return row is null ? null : Mapper.ToCategory(row);
    });

    public Task<StoreResult<Category>> CreateCategory(string name) => Write(async c =>
    {
        if (await CategoryNameTaken(c, name, -1))
        {
            return Conflict<Category>(ErrorCode.CategoryTaken);
        }

        var row = new CategoryEntity { Name = name, IsActive = true };
        c.Categories.Add(row);
        await c.SaveChangesAsync();
        return Ok(Mapper.ToCategory(row));
    });

    public Task<StoreResult<Category>> RenameCategory(long id, string name) => Write(async c =>
    {
        var row = await c.Categories.FirstOrDefaultAsync(k => k.Id == id);
        if (row is null)
        {
            return NotFound<Category>();
        }

        if (await CategoryNameTaken(c, name, id))
        {
            return Conflict<Category>(ErrorCode.CategoryTaken);
        }

        row.Name = name;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToCategory(row));
    });

    public Task<StoreResult<Category>> SetCategoryActive(long id, bool active) => Write(async c =>
    {
        var row = await c.Categories.FirstOrDefaultAsync(k => k.Id == id);
        if (row is null)
        {
            return NotFound<Category>();
        }

        row.IsActive = active;
        await c.SaveChangesAsync();
        return Ok(Mapper.ToCategory(row));
    });

    // ---- import

    public Task<InsertResult> InsertImported(IReadOnlyList<ImportedRequest> rows, Instant now)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Write(async c =>
        {
            if (rows.Count == 0)
            {
                return new InsertResult(0, 0);
            }

            var keys = rows.Select(r => r.ImportKey).Distinct().ToList();
            var known = (await c.Requests.Where(r => keys.Contains(r.ImportKey)).Select(r => r.ImportKey).ToListAsync())
                .ToHashSet(StringComparer.Ordinal);
            var users = await c.Users.AsNoTracking().Where(u => u.IsActive).Select(u => new { u.Id, u.Role }).ToListAsync();
            var mechanics = users.Where(u => u.Role == "mechanic").Select(u => u.Id).ToList();
            var everyone = users.Select(u => u.Id).ToList();
            var windowStart = Mapper.ToDb(RepeatRule.WindowStart(now));
            var nowDb = Mapper.ToDb(now);

            var inserted = 0;
            var skipped = 0;
            foreach (var row in rows)
            {
                if (!known.Add(row.ImportKey))
                {
                    skipped++;
                    continue;
                }

                var request = new RequestEntity
                {
                    VehicleId = row.VehicleId,
                    CategoryId = row.CategoryId,
                    Description = row.Description,
                    Urgency = Mapper.ToDb(row.Urgency),
                    Status = Mapper.ToDb(RequestStatus.New),
                    AttachmentUrl = row.AttachmentUrl,
                    ImportKey = row.ImportKey,
                    SourceRow = row.SourceRow,
                    CreatedAt = Mapper.ToDb(row.ReportedAt),
                    ImportedAt = nowDb,
                    UpdatedAt = nowDb,
                };
                c.Requests.Add(request);
                await c.SaveChangesAsync();

                c.StatusChanges.Add(new StatusChangeEntity
                {
                    RequestId = request.Id,
                    FromStatus = null,
                    ToStatus = request.Status,
                    UserId = null,
                    At = request.CreatedAt,
                });

                var kind = row.Urgency == Urgency.High ? NotificationKind.Critical : NotificationKind.NewRequest;
                foreach (var userId in mechanics)
                {
                    c.Notifications.Add(NewNotification(userId, request.Id, kind, nowDb));
                }

                var pairCount = await c.Requests.CountAsync(r =>
                    r.VehicleId == row.VehicleId
                    && r.CategoryId == row.CategoryId
                    && r.Status != "rejected"
                    && r.CreatedAt >= windowStart);
                if (RepeatRule.IsRepeating(pairCount))
                {
                    foreach (var userId in everyone)
                    {
                        c.Notifications.Add(NewNotification(userId, request.Id, NotificationKind.Repeat, nowDb));
                    }
                }

                await c.SaveChangesAsync();
                c.ChangeTracker.Clear();
                inserted++;
            }

            return new InsertResult(inserted, skipped);
        });
    }

    public Task RecordImportRun(ImportRunInput run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Write(async c =>
        {
            c.ImportRuns.Add(new ImportRunEntity
            {
                StartedAt = Mapper.ToDb(run.StartedAt),
                FinishedAt = Mapper.ToDb(run.FinishedAt),
                UserId = run.UserId,
                RowsRead = run.RowsRead,
                Imported = run.Imported,
                Skipped = run.Skipped,
                Failed = run.Failed,
                ErrorCode = run.ErrorCode is null ? null : Mapper.ToDb(run.ErrorCode.Value),
                Log = run.Log,
            });
            await c.SaveChangesAsync();
            return true;
        });
    }

    public Task<IReadOnlyList<ImportRun>> ListImportRuns(int limit) => Read<IReadOnlyList<ImportRun>>(async c =>
        (await c.ImportRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).Take(Math.Max(0, limit)).ToListAsync())
        .Select(Mapper.ToImportRun)
        .ToList());

    // ---- requests

    public Task<Page<RequestRow>> ListRequests(RequestFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Read(async c =>
        {
            var statuses = filter.Statuses is { Length: > 0 }
                ? filter.Statuses.ToList()
                : filter.OpenOnly ? StatusRules.OpenStatuses.ToList() : null;
            var requests = c.Requests.AsNoTracking();
            if (statuses is not null)
            {
                var names = statuses.Select(Mapper.ToDb).ToList();
                requests = requests.Where(r => names.Contains(r.Status));
            }

            if (filter.Urgency is not null)
            {
                var urgency = Mapper.ToDb(filter.Urgency.Value);
                requests = requests.Where(r => r.Urgency == urgency);
            }

            if (filter.CategoryId is not null)
            {
                var categoryId = filter.CategoryId.Value;
                requests = requests.Where(r => r.CategoryId == categoryId);
            }

            var text = Text.PrepareQuery(filter.Query, MaxQueryLength);
            var closedView = statuses is { Count: > 0 } && statuses.All(s => !StatusRules.IsOpen(s));
            if (text is null)
            {
                // No text to compare: the database counts, orders and cuts the page, so only one page is read.
                var joined = Joined(c, requests);
                var total = await joined.CountAsync();
                var pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
                var number = Math.Clamp(filter.PageNumber, 1, pageCount);
                var sorted = closedView
                    ? joined.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    : joined.OrderBy(r => r.Urgency == "high" ? 0 : r.Urgency == "medium" ? 1 : 2).ThenBy(r => r.CreatedAt).ThenBy(r => r.Id);
                var rows = await sorted.Skip((number - 1) * PageSize).Take(PageSize).ToListAsync();
                return new Page<RequestRow>(rows.Select(ToRequestRow).ToList(), number, pageCount, total);
            }

            // A text search folds case and Unicode forms, which the database cannot do, so the candidates are read and compared here.
            var plate = Text.NormalizePlate(text);
            var items = (await Joined(c, requests).ToListAsync()).Where(r =>
                Text.Fold(r.FleetNumber).Contains(text, StringComparison.Ordinal)
                || Text.Fold(r.PlateNumber).Contains(text, StringComparison.Ordinal)
                || (plate.Length > 0 && Text.NormalizePlate(r.PlateNumber).Contains(plate, StringComparison.Ordinal))
                || Text.Fold(r.Make).Contains(text, StringComparison.Ordinal)
                || Text.Fold(r.Model).Contains(text, StringComparison.Ordinal)
                || Text.Fold(r.CategoryName).Contains(text, StringComparison.Ordinal)
                || Text.Fold(r.Description).Contains(text, StringComparison.Ordinal)).ToList();

            IEnumerable<ListItem> ordered = closedView
                ? items.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                : items.OrderBy(r => UrgencyRank(r.Urgency)).ThenBy(r => r.CreatedAt).ThenBy(r => r.Id);
            return PageOf(ordered.Select(ToRequestRow).ToList(), filter.PageNumber);
        });
    }

    public Task<RequestDetails?> GetRequest(long id) => Read(c => LoadDetails(c, id));

    public Task<StoreResult<RequestDetails>> ChangeStatus(long id, StatusChangeInput input, Instant now)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Write(async c =>
        {
            var row = await c.Requests.FirstOrDefaultAsync(r => r.Id == id);
            if (row is null)
            {
                return NotFound<RequestDetails>();
            }

            var current = Mapper.ToStatus(row.Status);
            if (current != input.To)
            {
                if (!StatusRules.IsAllowed(current, input.To))
                {
                    return Conflict<RequestDetails>(ErrorCode.TransitionNotAllowed);
                }

                var nowDb = Mapper.ToDb(now);
                row.Status = Mapper.ToDb(input.To);
                row.UpdatedAt = nowDb;
                row.DiagnosisText = input.DiagnosisText ?? row.DiagnosisText;
                row.WorkDoneText = input.WorkDoneText ?? row.WorkDoneText;
                row.PartsNote = input.PartsNote ?? row.PartsNote;
                row.RejectReason = input.RejectReason ?? row.RejectReason;
                if (input.To == RequestStatus.Accepted)
                {
                    row.AssignedUserId = input.UserId;
                }

                if (input.To == RequestStatus.Closed)
                {
                    row.ClosedAt = nowDb;
                }

                c.StatusChanges.Add(new StatusChangeEntity
                {
                    RequestId = id,
                    FromStatus = Mapper.ToDb(current),
                    ToStatus = row.Status,
                    UserId = input.UserId,
                    At = nowDb,
                });
                await c.SaveChangesAsync();
            }

            var details = await LoadDetails(c, id);
            return Ok(details!);
        });
    }

    public Task<VehicleCard?> GetVehicleCard(long vehicleId, Instant now) => Read(async c =>
    {
        var vehicleRow = await c.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId);
        if (vehicleRow is null)
        {
            return null;
        }

        var all = await Joined(c, c.Requests.AsNoTracking().Where(r => r.VehicleId == vehicleId)).ToListAsync();
        var open = all.Where(r => StatusRules.IsOpen(Mapper.ToStatus(r.Status)))
            .OrderBy(r => UrgencyRank(r.Urgency)).ThenBy(r => r.CreatedAt).ThenBy(r => r.Id)
            .Select(ToRequestRow)
            .ToList();
        var finished = all.Where(r => r.Status == "closed")
            .OrderByDescending(r => r.ClosedAt).ThenByDescending(r => r.Id)
            .Take(10)
            .Select(ToHistoryRow)
            .ToList();
        var windowStart = Mapper.ToDb(RepeatRule.WindowStart(now));
        var repeating = all.Where(r => r.Status != "rejected" && r.CreatedAt >= windowStart)
            .GroupBy(r => new { r.CategoryId, r.CategoryName })
            .Where(g => RepeatRule.IsRepeating(g.Count()))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.CategoryId)
            .Select(g => new RepeatInfo(g.Key.CategoryId, g.Key.CategoryName, g.Count()))
            .ToList();
        var state = VehicleStateRule.Compute(all.Select(r => Mapper.ToStatus(r.Status)));
        return new VehicleCard(Mapper.ToVehicle(vehicleRow), state, open, finished, repeating);
    });

    public Task<Page<HistoryRow>> ListHistory(HistoryFilter filter, Instant now)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Read(async c =>
        {
            // The database counts and cuts the page: the history only grows, so reading all of it for one page would not scale.
            var query = HistoryQuery(c, filter, now);
            var total = await query.CountAsync();
            var pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
            var number = Math.Clamp(filter.PageNumber, 1, pageCount);
            var rows = await query.Skip((number - 1) * PageSize).Take(PageSize).ToListAsync();
            return new Page<HistoryRow>(rows.Select(ToHistoryRow).ToList(), number, pageCount, total);
        });
    }

    public Task<IReadOnlyList<HistoryRow>> ExportHistory(HistoryFilter filter, Instant now, int limit)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Read<IReadOnlyList<HistoryRow>>(async c =>
            (await HistoryQuery(c, filter, now).Take(Math.Max(0, limit)).ToListAsync()).Select(ToHistoryRow).ToList());
    }

    // ---- notifications

    public Task<Page<Notification>> ListNotifications(long userId, int pageNumber) => Read(async c =>
    {
        var rows = await c.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .ToListAsync();
        return PageOf(rows.Select(Mapper.ToNotification).ToList(), pageNumber);
    });

    public Task<int> CountUnread(long userId) => Read(c => c.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null));

    public Task<StoreResult<Notification>> MarkRead(long userId, long id, Instant now) => Write(async c =>
    {
        var row = await c.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);
        if (row is null)
        {
            return NotFound<Notification>();
        }

        row.ReadAt ??= Mapper.ToDb(now);
        await c.SaveChangesAsync();
        return Ok(Mapper.ToNotification(row));
    });

    public Task MarkAllRead(long userId, Instant now) => Write(async c =>
    {
        var nowDb = Mapper.ToDb(now);
        await c.Notifications.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, nowDb));
        return true;
    });

    public Task<int> ScanStale(Instant now, int staleHours) => Write(async c =>
    {
        var threshold = Mapper.ToDb(now.AddHours(-staleHours));
        var stale = await c.Requests.AsNoTracking()
            .Where(r => r.Status == "new" && r.ImportedAt <= threshold)
            .Select(r => r.Id)
            .ToListAsync();
        if (stale.Count == 0)
        {
            return 0;
        }

        var userIds = await c.Users.AsNoTracking().Where(u => u.IsActive).Select(u => u.Id).ToListAsync();
        var existing = (await c.Notifications.AsNoTracking()
                .Where(n => n.Kind == "stale" && stale.Contains(n.RequestId))
                .Select(n => new { n.UserId, n.RequestId })
                .ToListAsync())
            .Select(n => (n.UserId, n.RequestId))
            .ToHashSet();
        var nowDb = Mapper.ToDb(now);
        var created = 0;
        foreach (var requestId in stale)
        {
            foreach (var userId in userIds)
            {
                if (existing.Add((userId, requestId)))
                {
                    c.Notifications.Add(NewNotification(userId, requestId, NotificationKind.Stale, nowDb));
                    created++;
                }
            }
        }

        await c.SaveChangesAsync();
        return created;
    });

    // ---- analytics and service

    // Loads everything the analytics need up to the end of the period: all vehicles and categories,
    // requests created before `periodEnd` (older open requests and the repeat window need them) and their changes.
    public Task<AnalyticsInput> LoadAnalyticsInput(Instant periodStart, Instant periodEnd) => Read(async c =>
    {
        var end = Mapper.ToDb(periodEnd);
        var vehicles = (await c.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync()).Select(Mapper.ToVehicle).ToList();
        var categories = (await c.Categories.AsNoTracking().OrderBy(k => k.Id).ToListAsync()).Select(Mapper.ToCategory).ToList();
        var requests = (await c.Requests.AsNoTracking().Where(r => r.CreatedAt < end).OrderBy(r => r.Id).ToListAsync())
            .Select(Mapper.ToRequest)
            .ToList();
        var requestIds = requests.Select(r => r.Id).ToList();
        var changes = (await c.StatusChanges.AsNoTracking().Where(s => requestIds.Contains(s.RequestId)).OrderBy(s => s.Id).ToListAsync())
            .Select(Mapper.ToStatusChange)
            .ToList();
        _ = periodStart;
        return new AnalyticsInput(vehicles, requests, changes, categories);
    });

    public Task<int> SchemaVersion() => Read(async c => (await c.Database.GetAppliedMigrationsAsync()).Count());

    public async Task<bool> Ping()
    {
        await using var c = new FleetDbContext(_options);
        return await c.Database.CanConnectAsync();
    }

    // ---- internals

    private sealed class ListItem
    {
        public long Id { get; set; }

        public long VehicleId { get; set; }

        public long CategoryId { get; set; }

        public string FleetNumber { get; set; } = string.Empty;

        public string PlateNumber { get; set; } = string.Empty;

        public string Make { get; set; } = string.Empty;

        public string Model { get; set; } = string.Empty;

        public string CategoryName { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Urgency { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public DateTime? ClosedAt { get; set; }
    }

    private static IQueryable<ListItem> Joined(FleetDbContext c, IQueryable<RequestEntity> requests) =>
        from r in requests
        join v in c.Vehicles.AsNoTracking() on r.VehicleId equals v.Id
        join k in c.Categories.AsNoTracking() on r.CategoryId equals k.Id
        select new ListItem
        {
            Id = r.Id,
            VehicleId = r.VehicleId,
            CategoryId = r.CategoryId,
            FleetNumber = v.FleetNumber,
            PlateNumber = v.PlateNumber,
            Make = v.Make,
            Model = v.Model,
            CategoryName = k.Name,
            Description = r.Description,
            Urgency = r.Urgency,
            Status = r.Status,
            CreatedAt = r.CreatedAt,
            ClosedAt = r.ClosedAt,
        };

    private static IQueryable<ListItem> HistoryQuery(FleetDbContext c, HistoryFilter filter, Instant now)
    {
        var requests = c.Requests.AsNoTracking();
        if (filter.VehicleId is not null)
        {
            var vehicleId = filter.VehicleId.Value;
            requests = requests.Where(r => r.VehicleId == vehicleId);
        }

        if (filter.CategoryId is not null)
        {
            var categoryId = filter.CategoryId.Value;
            requests = requests.Where(r => r.CategoryId == categoryId);
        }

        if (filter.PeriodDays is not null)
        {
            var since = Mapper.ToDb(now.AddDays(-filter.PeriodDays.Value));
            requests = requests.Where(r => r.CreatedAt >= since);
        }

        if (filter.FinishedOnly)
        {
            requests = requests.Where(r => r.Status == "closed" || r.Status == "rejected");
        }

        return Joined(c, requests).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
    }

    private static RequestRow ToRequestRow(ListItem r) => new(
        r.Id, r.FleetNumber, r.PlateNumber, r.Make, r.Model, r.CategoryName,
        Mapper.ToUrgency(r.Urgency), Mapper.ToStatus(r.Status), Mapper.ToInstant(r.CreatedAt));

    private static HistoryRow ToHistoryRow(ListItem r) => new(
        r.Id, r.VehicleId, r.FleetNumber, r.PlateNumber, r.CategoryName, r.Description,
        Mapper.ToStatus(r.Status), Mapper.ToInstant(r.CreatedAt), Mapper.ToInstant(r.ClosedAt));

    private static int UrgencyRank(string urgency) => urgency switch
    {
        "high" => 0,
        "medium" => 1,
        _ => 2,
    };

    private static Page<T> PageOf<T>(IReadOnlyList<T> all, int pageNumber)
    {
        var total = all.Count;
        var pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
        var page = Math.Clamp(pageNumber, 1, pageCount);
        return new Page<T>(all.Skip((page - 1) * PageSize).Take(PageSize).ToList(), page, pageCount, total);
    }

    private static async Task<RequestDetails?> LoadDetails(FleetDbContext c, long id)
    {
        var request = await c.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (request is null)
        {
            return null;
        }

        var vehicle = await c.Vehicles.AsNoTracking().FirstAsync(v => v.Id == request.VehicleId);
        var category = await c.Categories.AsNoTracking().FirstAsync(k => k.Id == request.CategoryId);
        var changes = await c.StatusChanges.AsNoTracking()
            .Where(s => s.RequestId == id)
            .OrderBy(s => s.At).ThenBy(s => s.Id)
            .ToListAsync();
        string? assigned = null;
        if (request.AssignedUserId is not null)
        {
            var userId = request.AssignedUserId.Value;
            assigned = await c.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync();
        }

        return new RequestDetails(
            Mapper.ToRequest(request),
            Mapper.ToVehicle(vehicle),
            Mapper.ToCategory(category),
            changes.Select(Mapper.ToStatusChange).ToList(),
            assigned);
    }

    private static NotificationEntity NewNotification(long userId, long requestId, NotificationKind kind, DateTime createdAt) => new()
    {
        UserId = userId,
        RequestId = requestId,
        Kind = Mapper.ToDb(kind),
        CreatedAt = createdAt,
    };

    private static async Task<bool> IsLastActiveAdmin(FleetDbContext c, UserEntity user) =>
        user.IsActive
        && user.Role == "admin"
        && !await c.Users.AnyAsync(u => u.Id != user.Id && u.IsActive && u.Role == "admin");

    private static async Task<ErrorCode?> VehicleConflict(FleetDbContext c, VehicleInput input, long exceptId)
    {
        var fleetKey = Text.Fold(input.FleetNumber.Trim());
        var plateKey = Text.NormalizePlate(input.PlateNumber);
        var others = await c.Vehicles.AsNoTracking()
            .Where(v => v.Id != exceptId)
            .Select(v => new { v.FleetNumber, v.PlateNumber })
            .ToListAsync();
        if (others.Any(v => Text.Fold(v.FleetNumber.Trim()) == fleetKey))
        {
            return ErrorCode.FleetNumberTaken;
        }

        if (others.Any(v => Text.NormalizePlate(v.PlateNumber) == plateKey))
        {
            return ErrorCode.PlateTaken;
        }

        return null;
    }

    private static async Task<bool> CategoryNameTaken(FleetDbContext c, string name, long exceptId)
    {
        var key = Text.Fold(name.Trim());
        var others = await c.Categories.AsNoTracking().Where(k => k.Id != exceptId).Select(k => k.Name).ToListAsync();
        return others.Any(n => Text.Fold(n.Trim()) == key);
    }

    private static StoreResult<T> Ok<T>(T value) => new(StoreStatus.Ok, value, null);

    private static StoreResult<T> NotFound<T>() => new(StoreStatus.NotFound, default, null);

    private static StoreResult<T> Conflict<T>(ErrorCode code) => new(StoreStatus.Conflict, default, code);

    private async Task<T> Read<T>(Func<FleetDbContext, Task<T>> action)
    {
        try
        {
            await using var context = new FleetDbContext(_options);
            return await action(context);
        }
        catch (Exception e) when (IsConnectionFailure(e))
        {
            throw Unavailable(e);
        }
    }

    // Every write runs in one transaction that first takes the application advisory lock,
    // so two clients write one after another and re-read the state under the lock.
    private async Task<T> Write<T>(Func<FleetDbContext, Task<T>> action)
    {
        try
        {
            await using var context = new FleetDbContext(_options);
            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockKey})");
            var result = await action(context);
            await transaction.CommitAsync();
            return result;
        }
        catch (Exception e) when (IsConnectionFailure(e))
        {
            // The transaction was not committed, so nothing of the command stays in the database.
            throw Unavailable(e);
        }
    }

    // A lost or refused connection, a timeout or a server that is shutting down; an error of the SQL itself is not one.
    public static bool IsConnectionFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is TimeoutException)
        {
            return true;
        }

        return FindNpgsql(exception) is { } npgsql
            && (npgsql is not PostgresException server
                || server.SqlState.StartsWith("08", StringComparison.Ordinal)
                || server.SqlState.StartsWith("57P", StringComparison.Ordinal)
                || server.SqlState == "53300");
    }

    private static FleetStoreException Unavailable(Exception inner) =>
        new(ErrorCode.DatabaseUnavailable, "The database is not reachable.", inner);

    private async Task Migrate()
    {
        try
        {
            await using var context = new FleetDbContext(_options);
            await context.Database.OpenConnectionAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock({LockKey})");
            try
            {
                var known = context.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
                var unknown = (await context.Database.GetAppliedMigrationsAsync()).FirstOrDefault(id => !known.Contains(id));
                if (unknown is not null)
                {
                    throw new FleetStoreException(ErrorCode.SchemaNewer, $"The database has an unknown migration: {unknown}.");
                }

                await context.Database.MigrateAsync();
            }
            finally
            {
                await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock({LockKey})");
            }
        }
        catch (Exception ex) when (FindNpgsql(ex) is not null)
        {
            var npgsql = FindNpgsql(ex)!;
            throw npgsql is PostgresException { SqlState: "28P01" or "28000" }
                ? new FleetStoreException(ErrorCode.DatabaseAccessDenied, "The database refused the credentials.", npgsql)
                : new FleetStoreException(ErrorCode.DatabaseUnavailable, "The database is not reachable.", npgsql);
        }
    }

    // EF wraps transient connection failures in an InvalidOperationException, so the database error is searched for
    // along the chain of inner exceptions.
    private static NpgsqlException? FindNpgsql(Exception exception)
    {
        Exception? current = exception;
        while (current is not null)
        {
            if (current is NpgsqlException found)
            {
                return found;
            }

            current = current.InnerException;
        }

        return null;
    }
}
