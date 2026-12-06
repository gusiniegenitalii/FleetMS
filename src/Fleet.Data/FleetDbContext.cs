using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fleet.Data;

public sealed class FleetDbContext(DbContextOptions<FleetDbContext> options) : DbContext(options)
{
    public DbSet<UserEntity> Users => Set<UserEntity>();

    public DbSet<VehicleEntity> Vehicles => Set<VehicleEntity>();

    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();

    public DbSet<RequestEntity> Requests => Set<RequestEntity>();

    public DbSet<StatusChangeEntity> StatusChanges => Set<StatusChangeEntity>();

    public DbSet<NotificationEntity> Notifications => Set<NotificationEntity>();

    public DbSet<ImportRunEntity> ImportRuns => Set<ImportRunEntity>();

    // Options shared by the application, the tests and the design-time factory.
    public static DbContextOptions<FleetDbContext> BuildOptions(string connectionString, string? schema = null)
    {
        var builder = new DbContextOptionsBuilder<FleetDbContext>();
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema));
        builder.UseSnakeCaseNamingConvention();
        return builder.Options;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<UserEntity>(e =>
        {
            e.ToTable("users", t =>
            {
                t.HasCheckConstraint("ck_users_login", "char_length(login) > 0");
                t.HasCheckConstraint("ck_users_display_name", "char_length(display_name) BETWEEN 1 AND 100");
                t.HasCheckConstraint("ck_users_role", "role IN ('mechanic', 'admin')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasIndex(x => x.Login).IsUnique();
        });

        modelBuilder.Entity<VehicleEntity>(e =>
        {
            e.ToTable("vehicles", t =>
            {
                t.HasCheckConstraint("ck_vehicles_fleet_number", "char_length(fleet_number) BETWEEN 1 AND 10");
                t.HasCheckConstraint("ck_vehicles_plate_number", "char_length(plate_number) BETWEEN 1 AND 15");
                t.HasCheckConstraint("ck_vehicles_make", "char_length(make) BETWEEN 1 AND 50");
                t.HasCheckConstraint("ck_vehicles_model", "char_length(model) BETWEEN 1 AND 50");
                t.HasCheckConstraint("ck_vehicles_mileage_km", "mileage_km IS NULL OR mileage_km BETWEEN 0 AND 9999999");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasIndex(x => x.FleetNumber).IsUnique();
            e.HasIndex(x => x.PlateNumber).IsUnique();
        });

        modelBuilder.Entity<CategoryEntity>(e =>
        {
            e.ToTable("categories", t =>
                t.HasCheckConstraint("ck_categories_name", "char_length(name) BETWEEN 1 AND 50"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<RequestEntity>(e =>
        {
            e.ToTable("requests", t =>
            {
                t.HasCheckConstraint("ck_requests_description", "char_length(description) BETWEEN 1 AND 1000");
                t.HasCheckConstraint("ck_requests_urgency", "urgency IN ('low', 'medium', 'high')");
                t.HasCheckConstraint(
                    "ck_requests_status",
                    "status IN ('new', 'accepted', 'diagnosing', 'needs_repair', 'in_repair', 'waiting', 'checking', 'closed', 'rejected')");
                t.HasCheckConstraint("ck_requests_diagnosis_text", "diagnosis_text IS NULL OR char_length(diagnosis_text) <= 2000");
                t.HasCheckConstraint("ck_requests_work_done_text", "work_done_text IS NULL OR char_length(work_done_text) <= 2000");
                t.HasCheckConstraint("ck_requests_parts_note", "parts_note IS NULL OR char_length(parts_note) <= 500");
                t.HasCheckConstraint("ck_requests_reject_reason", "reject_reason IS NULL OR char_length(reject_reason) <= 500");
                t.HasCheckConstraint("ck_requests_attachment_url", "attachment_url IS NULL OR char_length(attachment_url) <= 500");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasOne<VehicleEntity>().WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CategoryEntity>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.AssignedUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ImportKey).IsUnique();
            e.HasIndex(x => new { x.Status, x.Urgency, x.CreatedAt });
            e.HasIndex(x => new { x.VehicleId, x.CategoryId, x.CreatedAt });
        });

        modelBuilder.Entity<StatusChangeEntity>(e =>
        {
            e.ToTable("status_changes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasOne<RequestEntity>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.RequestId, x.At });
        });

        modelBuilder.Entity<NotificationEntity>(e =>
        {
            e.ToTable("notifications", t =>
                t.HasCheckConstraint("ck_notifications_kind", "kind IN ('new_request', 'critical', 'stale', 'repeat')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<RequestEntity>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.ReadAt, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.RequestId, x.Kind }).IsUnique();
        });

        modelBuilder.Entity<ImportRunEntity>(e =>
        {
            e.ToTable("import_runs", t =>
            {
                t.HasCheckConstraint("ck_import_runs_rows_read", "rows_read >= 0");
                t.HasCheckConstraint("ck_import_runs_log", "log IS NULL OR char_length(log) <= 4000");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).UseIdentityAlwaysColumn();
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.StartedAt);
        });
    }
}

// Used only by dotnet-ef when it creates migrations; it never connects to the database.
public sealed class FleetDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FleetDbContext>
{
    public FleetDbContext CreateDbContext(string[] args) =>
        new(FleetDbContext.BuildOptions("Host=localhost;Database=fleet_design;Username=postgres"));
}
