using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Inventory.Application.DTOs;
using PhoneStore.Modules.Inventory.Application.Services;
using PhoneStore.Modules.Inventory.Domain.Entities;
using PhoneStore.Modules.Inventory.Infrastructure.Persistence;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class InventoryAuditTests(PhoneStoreApiFactory factory)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concurrent_imports_preserve_every_unit(bool existing)
    {
        var variant = Random.Shared.NextInt64(2_000_000, 3_000_000);
        if (existing)
        {
            using var seed = factory.Services.CreateScope();
            await seed.ServiceProvider.GetRequiredService<IInventoryService>()
                .ImportStockAsync(new ImportStockRequest(variant, 5, null), null);
        }
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IInventoryService>()
                .ImportStockAsync(new ImportStockRequest(variant, 1, null), null);
        }));
        using var verify = factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(existing ? 13 : 8, (await db.ProductStocks.SingleAsync(x => x.ProductVariantId == variant)).StockQuantity);
        var movements = await db.StockMovements.Where(x => x.ProductVariantId == variant)
            .OrderBy(x => x.Id).ToListAsync();
        Assert.All(movements.Zip(movements.Skip(1)), pair =>
            Assert.Equal(pair.First.QuantityAfter, pair.Second.QuantityBefore));
    }

    [Fact]
    public async Task Batch_failure_rolls_back_prior_lines_and_can_be_retried()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IInventoryService>();
        var first = Random.Shared.NextInt64(1_000_000, 2_000_000);
        var second = first + 1;
        db.ProductStocks.Add(ProductStock.Create(second, int.MaxValue));
        await db.SaveChangesAsync();
        var request = new ImportStockBatchRequest(
            [new ImportStockRequest(first, 2, null), new ImportStockRequest(second, 1, null)], null);
        await Assert.ThrowsAsync<ValidationException>(() => service.ImportStockBatchAsync(request, null));
        Assert.False(await db.ProductStocks.AsNoTracking().AnyAsync(stock => stock.ProductVariantId == first));
        Assert.False(await db.StockMovements.AnyAsync(movement => movement.ProductVariantId == first));
        await service.ImportStockAsync(new ImportStockRequest(first, 2, null), null);
        Assert.Equal(2, (await service.GetStockAsync(first)).Value.StockQuantity);
    }
}
