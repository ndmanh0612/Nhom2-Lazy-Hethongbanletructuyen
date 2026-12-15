using PhoneStore.Modules.Cart.Domain.Entities;
using CartEntity = PhoneStore.Modules.Cart.Domain.Entities.Cart;

namespace PhoneStore.Modules.Cart.Infrastructure.Repositories;

public interface ICartRepository
{
    Task<CartEntity?> GetActiveCartByUserAsync(long userId, CancellationToken cancellationToken = default);
    Task<CartEntity?> GetCartByGuestKeyAsync(string key, CancellationToken ct);
    Task<T> InTransactionAsync<T>(IReadOnlyList<string> lockKeys, Func<Task<T>> operation, CancellationToken ct);
    Task<CartEntity?> GetByIdAsync(long cartId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CartEntity>> GetByUserAsync(long userId, CancellationToken cancellationToken = default);
    Task<bool> ExistsActiveCartAsync(long userId, CancellationToken cancellationToken = default);
    Task AddAsync(CartEntity cart, CancellationToken cancellationToken = default);
    void Remove(CartEntity cart);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
