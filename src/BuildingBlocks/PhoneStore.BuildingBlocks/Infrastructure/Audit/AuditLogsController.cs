using PhoneStore.BuildingBlocks.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Common;

namespace PhoneStore.BuildingBlocks.Infrastructure.Audit;

[ApiController]
[Route("api/v1/admin/audit-logs")]
[Authorize(Policy = AuthorizationPolicies.RequireAdmin)]
public sealed class AuditLogsController(AuditDbContext database) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(int page = 1, int pageSize = 20, long? actorId = null,
        string? action = null, DateTimeOffset? fromDate = null, DateTimeOffset? toDate = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page, 1, 1_000_000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = database.AuditLogs.AsNoTracking();
        if (actorId.HasValue) query = query.Where(x => x.ActorId == actorId);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(x => x.Action == action);
        if (fromDate.HasValue) query = query.Where(x => x.OccurredAt >= fromDate);
        if (toDate.HasValue) query = query.Where(x => x.OccurredAt <= toDate);
        var count = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AuditLogEntry>>.Ok(PagedResult<AuditLogEntry>.Create(items, page, pageSize, count)));
    }
}
