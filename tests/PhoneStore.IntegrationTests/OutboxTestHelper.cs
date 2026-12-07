using System.Collections.Concurrent;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Contracts.Order;
using PhoneStore.Modules.Order.Infrastructure.Persistence;

namespace PhoneStore.IntegrationTests;

internal static class OutboxTestHelper
{
    internal static async Task WaitForOrderAsync(PhoneStoreApiFactory factory, long orderId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var scope = factory.Services.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
            if (await database.OutboxMessages.AnyAsync(x => x.OrderId == orderId && x.ProcessedAt != null)) return;
            await Task.Delay(100);
        }
        throw new TimeoutException($"Outbox did not process order {orderId}.");
    }

    internal static async Task WaitForPendingAsync(PhoneStoreApiFactory factory)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var scope = factory.Services.CreateScope();
            if (!await scope.ServiceProvider.GetRequiredService<OrderDbContext>().OutboxMessages
                    .AnyAsync(x => x.ProcessedAt == null)) return;
            await Task.Delay(100);
        }
        throw new TimeoutException("Outbox backlog was not drained.");
    }
}

// Registered only in the test host. Throws AFTER the real Inventory handler to exercise savepoint rollback.
public sealed class FailOnceOrderCancelledHandler : INotificationHandler<OrderCancelled>
{
    internal static readonly ConcurrentDictionary<long, byte> Orders = new();
    public Task Handle(OrderCancelled notification, CancellationToken cancellationToken)
    {
        if (Orders.TryRemove(notification.OrderId, out _))
            throw new InvalidOperationException("Injected failure after stock restoration.");
        return Task.CompletedTask;
    }
}
