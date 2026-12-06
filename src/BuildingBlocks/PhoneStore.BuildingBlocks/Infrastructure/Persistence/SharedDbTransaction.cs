using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PhoneStore.BuildingBlocks.Application;

namespace PhoneStore.BuildingBlocks.Infrastructure.Persistence;

public sealed class SharedDbTransaction(IEnumerable<DbContext> contexts) : ICheckoutTransaction
{
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
    {
        var participants = contexts.ToArray();
        if (participants.Length == 0)
            throw new InvalidOperationException("No transaction participants registered.");
        await using var transaction = await participants[0].Database.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var context in participants.Skip(1))
                await context.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
            var result = await operation();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            // SaveChanges may have accepted tracked state before the enclosing transaction failed.
            foreach (var context in participants)
                context.ChangeTracker.Clear();
            throw;
        }
        finally
        {
            foreach (var context in participants.Skip(1))
                await context.Database.UseTransactionAsync(null, CancellationToken.None);
        }
    }
}
