namespace PhoneStore.BuildingBlocks.Application;

/// <summary>Runs module operations on one relational connection and transaction.</summary>
public interface ICheckoutTransaction
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default);
}
