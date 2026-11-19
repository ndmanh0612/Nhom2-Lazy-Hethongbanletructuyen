using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.Modules.Catalog.Application.Services;

/// <summary>
/// Catalog là module sở hữu dữ liệu giá, vì vậy nó là nơi implement IProductPricingContract.
/// Các module khác (Cart, Order) chỉ phụ thuộc vào interface trong BuildingBlocks.
/// </summary>
public class ProductPricingContract : IProductPricingContract
{
    private readonly CatalogDbContext _dbContext;

    public ProductPricingContract(CatalogDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ProductVariantPricing?> GetVariantPricingAsync(
        long productVariantId,
        CancellationToken cancellationToken = default)
    {
        if (productVariantId <= 0)
        {
            return null;
        }

        var pricing = await (
            from variant in _dbContext.ProductVariants.AsNoTracking()
            join product in _dbContext.Products.AsNoTracking() on variant.ProductId equals product.Id
            where variant.Id == productVariantId && variant.IsActive && product.IsActive
            select new ProductVariantPricing(
                variant.Id,
                variant.ProductId,
                product.Name,
                variant.Sku,
                variant.Price,
                variant.StockQuantity,
                variant.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

        return pricing is null ? null : await ApplyFlashSaleAsync(pricing, cancellationToken);
    }

    /// <summary>
    /// Đang trong khung flash sale của phiên bản này và còn suất thì dùng giá flash sale;
    /// hết giờ / hết suất tự về giá thường.
    /// </summary>
    private async Task<ProductVariantPricing> ApplyFlashSaleAsync(ProductVariantPricing pricing, CancellationToken cancellationToken)
    {
        var occurrence = FlashSaleSchedule.Current(DateTimeOffset.UtcNow);

        var flash = await (
            from item in _dbContext.FlashSaleItems.AsNoTracking()
            join counter in _dbContext.FlashSaleCounters.AsNoTracking().Where(c => c.SaleDate == occurrence.SaleDate)
                on item.Id equals counter.FlashSaleItemId into counters
            from counter in counters.DefaultIfEmpty()
            where item.ProductVariantId == pricing.ProductVariantId
                && item.IsActive
                && item.SlotHour == occurrence.SlotHour
            select new
            {
                item.Id,
                item.FlashPrice,
                item.Quota,
                item.PerUserLimit,
                Sold = counter == null ? 0 : counter.Sold
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (flash is null || flash.Sold >= flash.Quota || flash.FlashPrice >= pricing.Price)
        {
            return pricing;
        }

        return pricing with
        {
            Price = flash.FlashPrice,
            FlashSaleItemId = flash.Id,
            FlashPerUserLimit = flash.PerUserLimit,
            FlashRemaining = flash.Quota - flash.Sold
        };
    }
}
