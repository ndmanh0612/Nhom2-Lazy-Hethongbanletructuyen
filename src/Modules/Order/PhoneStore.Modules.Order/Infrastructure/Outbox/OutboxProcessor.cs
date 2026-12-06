using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Contracts.Order;
using PhoneStore.Modules.Order.Infrastructure.Persistence;

namespace PhoneStore.Modules.Order.Infrastructure.Outbox;

public sealed class OutboxProcessor(OrderDbContext database, ICheckoutTransaction transaction,
    IDomainEventDispatcher dispatcher, ILogger<OutboxProcessor> logger)
{
    // A row lock coordinates multiple API replicas. Failures update retry state before commit.
    public Task<bool> ProcessOneAsync(CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(async () =>
        {
            var messages = await database.OutboxMessages.FromSqlRaw("""
                SELECT * FROM ordering.outbox_messages
                WHERE "ProcessedAt" IS NULL AND "NextAttemptAt" <= now()
                ORDER BY "OccurredAt", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).ToListAsync(cancellationToken);
            var message = messages.FirstOrDefault();
            if (message is null) return false;

            // A savepoint rolls back handler writes while preserving the row claim and retry state.
            var current = database.Database.CurrentTransaction!;
            await current.CreateSavepointAsync("outbox_handler", cancellationToken);
            try
            {
                if (message.EventType != nameof(OrderCancelled))
                    throw new InvalidOperationException("Unsupported outbox event type.");
                var notification = JsonSerializer.Deserialize<OrderCancelled>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid outbox payload.");
                await dispatcher.DispatchAsync([notification], cancellationToken);
                message.ProcessedAt = DateTimeOffset.UtcNow;
                message.LastError = null;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await current.RollbackToSavepointAsync("outbox_handler", cancellationToken);
                message.Attempts++;
                message.LastError = exception.GetType().Name; // No potentially sensitive exception payload.
                message.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(message.Attempts, 8))));
                logger.LogError(exception, "Outbox event {EventId} for order {OrderId} failed, attempt {Attempts}",
                    message.Id, message.OrderId, message.Attempts);
            }
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
}

public sealed class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Fresh contexts for every attempt, including after handler/connection failures.
                using var scope = scopes.CreateScope();
                var processed = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOneAsync(stoppingToken);
                if (!processed) await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox worker failed; retrying");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
