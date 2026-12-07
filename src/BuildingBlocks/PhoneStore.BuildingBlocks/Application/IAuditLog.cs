using Microsoft.EntityFrameworkCore;

namespace PhoneStore.BuildingBlocks.Application;

/// <summary>Stages an audit record in the same SaveChanges transaction as the business change.</summary>
public interface IAuditLog
{
    void Record(DbContext context, string action, string entityType, string entityId, string changesJson);
}
