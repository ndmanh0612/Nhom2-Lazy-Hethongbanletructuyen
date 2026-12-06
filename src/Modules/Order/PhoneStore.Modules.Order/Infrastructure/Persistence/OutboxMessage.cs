using System.Text.Json;
using PhoneStore.BuildingBlocks.Contracts.Order;

namespace PhoneStore.Modules.Order.Infrastructure.Persistence;

public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long OrderId { get; set; }
    public string EventType { get; set; } = nameof(OrderCancelled);
    public string Payload { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;
    public string? LastError { get; set; }

    public static OutboxMessage From(OrderCancelled notification) => new()
    {
        OrderId = notification.OrderId,
        Payload = JsonSerializer.Serialize(notification),
        OccurredAt = notification.OccurredOn
    };
}
