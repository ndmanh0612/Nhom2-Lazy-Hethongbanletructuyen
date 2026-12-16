using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Cart.Infrastructure.Repositories;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class CartLockAuditTests(PhoneStoreApiFactory factory)
{
    [Fact]
    public async Task Checkout_locks_the_owner_even_before_an_active_cart_exists()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CartDbContext>();
        var repo = scope.ServiceProvider.GetRequiredService<ICartRepository>();
        var user = Random.Shared.NextInt64(5_000_000, 6_000_000);
        await using var transaction = await db.Database.BeginTransactionAsync();
        Assert.Null(await repo.GetActiveCartByUserAsync(user));
        await using var connection = new NpgsqlConnection(factory.TestConnectionString);
        await connection.OpenAsync();
        await using var probe = new NpgsqlCommand(
            "SELECT pg_try_advisory_xact_lock(hashtextextended(@key, 0))", connection);
        probe.Parameters.AddWithValue("key", $"cart:user:{user}");
        Assert.Equal(false, await probe.ExecuteScalarAsync());
        await transaction.CommitAsync();
        Assert.Equal(true, await probe.ExecuteScalarAsync());
    }
}
