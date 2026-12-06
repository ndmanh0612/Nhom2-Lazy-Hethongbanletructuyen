using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Application;

namespace PhoneStore.BuildingBlocks.Infrastructure.Audit;

public sealed class AuditLogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public long? ActorId { get; set; }
    public string? RequestId { get; set; }
    public string? IpAddress { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string ChangesJson { get; set; } = "{}";
}

public sealed class AuditLog(ICurrentUser user, IHttpContextAccessor accessor) : IAuditLog
{
    public void Record(DbContext context, string action, string entityType, string entityId, string changesJson)
    {
        // A caller may retry SaveChanges with the same tracker after a transient failure.
        if (context.ChangeTracker.Entries<AuditLogEntry>().Any(x => x.State == EntityState.Added
            && x.Entity.Action == action && x.Entity.EntityType == entityType
            && x.Entity.EntityId == entityId && x.Entity.ChangesJson == changesJson)) return;
        context.Set<AuditLogEntry>().Add(new AuditLogEntry
        {
            ActorId = user.UserId,
            RequestId = accessor.HttpContext?.TraceIdentifier,
            IpAddress = accessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            Action = action, EntityType = entityType, EntityId = entityId, ChangesJson = changesJson
        });
    }
}

public static class AuditModel
{
    public static void ConfigureAudit(this ModelBuilder model, bool ownsTable = false)
    {
        model.Entity<AuditLogEntry>(entity =>
        {
            entity.ToTable("audit_logs", "audit", table => table.ExcludeFromMigrations(!ownsTable));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Action).HasMaxLength(80);
            entity.Property(x => x.EntityType).HasMaxLength(80);
            entity.Property(x => x.EntityId).HasMaxLength(80);
            entity.Property(x => x.RequestId).HasMaxLength(128);
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.ChangesJson).HasColumnType("jsonb");
            entity.HasIndex(x => new { x.OccurredAt, x.Id });
            entity.HasIndex(x => x.ActorId);
        });
    }
}

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ConfigureAudit(true);
}
