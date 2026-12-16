using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class EngagementAuditTests(PhoneStoreApiFactory factory)
{
    [Fact]
    public async Task Concurrent_review_and_wishlist_requests_remain_unique()
    {
        using var seed = factory.Services.CreateScope();
        var product = await seed.ServiceProvider.GetRequiredService<CatalogDbContext>()
            .Products.Where(x => x.IsActive).Select(x => x.Id).FirstAsync();
        var user = Random.Shared.NextInt64(3_000_000, 4_000_000);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            using var scope = factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IEngagementService>();
            await service.UpsertReviewAsync(product, user, new("Test", i % 5 + 1, $"Review {i}"));
            await service.AddToWishlistAsync(user, product);
        }));
        using var verify = factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<CatalogDbContext>();
        Assert.Equal(1, await db.Reviews.CountAsync(x => x.ProductId == product && x.UserId == user));
        Assert.Equal(1, await db.WishlistItems.CountAsync(x => x.ProductId == product && x.UserId == user));
    }

    [Fact]
    public async Task Wishlist_does_not_hide_non_duplicate_storage_failures()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(factory.TestConnectionString).AddInterceptors(new FailingSave()).Options;
        using var db = new CatalogDbContext(options);
        var product = await db.Products.Where(x => x.IsActive).Select(x => x.Id).FirstAsync();
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            new EngagementService(db).AddToWishlistAsync(4_000_001, product));
    }

    private sealed class FailingSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => throw new DbUpdateException("Simulated storage failure");
    }
}
