using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.Modules.Catalog.Application.Services;

/// <summary>
/// Giữ / hoàn suất flash sale. Mỗi (sản phẩm, ngày) có một dòng bộ đếm; giữ suất khoá dòng này
/// (FOR UPDATE) nên người mua đồng thời được xử lý lần lượt và không bán quá số suất.
/// </summary>
public class FlashSaleContract : IFlashSaleContract
{
    private readonly CatalogDbContext _db;

    public FlashSaleContract(CatalogDbContext db) => _db = db;

    public async Task<FlashSaleReserveResult> TryReserveAsync(
        long userId,
        long orderId,
        IReadOnlyCollection<FlashSaleReserveItem> items,
        CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
        {
            return FlashSaleReserveResult.Ok();
        }

        var occurrence = FlashSaleSchedule.Current(DateTimeOffset.UtcNow);
        var requested = items
            .GroupBy(i => i.FlashSaleItemId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        // Khoá theo thứ tự id tăng dần để tránh deadlock giữa các giao dịch.
        foreach (var itemId in requested.Keys.OrderBy(id => id))
        {
            var quantity = requested[itemId];

            var flashItem = await _db.FlashSaleItems.AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == itemId, cancellationToken);
            if (flashItem is null || !flashItem.IsActive || flashItem.SlotHour != occurrence.SlotHour)
            {
                return FlashSaleReserveResult.Fail("Khung giờ flash sale đã kết thúc. Vui lòng kiểm tra lại giỏ hàng.");
            }

            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO catalog.flash_sale_counters ("FlashSaleItemId", "SaleDate", "Sold")
                VALUES ({itemId}, {occurrence.SaleDate}, 0)
                ON CONFLICT ("FlashSaleItemId", "SaleDate") DO NOTHING
                """,
                cancellationToken);

            var counter = await _db.FlashSaleCounters
                .FromSqlInterpolated(
                    $"""
                    SELECT * FROM catalog.flash_sale_counters
                    WHERE "FlashSaleItemId" = {itemId} AND "SaleDate" = {occurrence.SaleDate}
                    FOR UPDATE
                    """)
                .FirstAsync(cancellationToken);

            if (counter.Sold + quantity > flashItem.Quota)
            {
                return FlashSaleReserveResult.Fail("Sản phẩm flash sale đã hết suất. Vui lòng cập nhật giỏ hàng.");
            }

            var alreadyBought = await _db.FlashSalePurchases
                .Where(p => p.FlashSaleItemId == itemId && p.SaleDate == occurrence.SaleDate && p.UserId == userId)
                .SumAsync(p => (int?)p.Quantity, cancellationToken) ?? 0;

            if (alreadyBought + quantity > flashItem.PerUserLimit)
            {
                return FlashSaleReserveResult.Fail(
                    $"Mỗi tài khoản chỉ mua tối đa {flashItem.PerUserLimit} sản phẩm flash sale mỗi khung giờ " +
                    $"(bạn đã mua {alreadyBought}). Vui lòng giảm số lượng hoặc xoá sản phẩm khỏi giỏ.");
            }

            counter.Sold += quantity;
            counter.Touch();
            _db.FlashSalePurchases.Add(FlashSalePurchase.Create(itemId, occurrence.SaleDate, userId, orderId, quantity));
        }

        await _db.SaveChangesAsync(cancellationToken);
        return FlashSaleReserveResult.Ok();
    }

    public async Task ReleaseByOrderAsync(long orderId, CancellationToken cancellationToken = default)
    {
        var purchases = await _db.FlashSalePurchases
            .Where(p => p.OrderId == orderId)
            .ToListAsync(cancellationToken);
        if (purchases.Count == 0)
        {
            return;
        }

        foreach (var group in purchases.GroupBy(p => (p.FlashSaleItemId, p.SaleDate)).OrderBy(g => g.Key.FlashSaleItemId))
        {
            var (itemId, saleDate) = group.Key;
            var counter = await _db.FlashSaleCounters
                .FromSqlInterpolated(
                    $"""
                    SELECT * FROM catalog.flash_sale_counters
                    WHERE "FlashSaleItemId" = {itemId} AND "SaleDate" = {saleDate}
                    FOR UPDATE
                    """)
                .FirstOrDefaultAsync(cancellationToken);

            if (counter is not null)
            {
                counter.Sold = Math.Max(0, counter.Sold - group.Sum(p => p.Quantity));
                counter.Touch();
            }
        }

        _db.FlashSalePurchases.RemoveRange(purchases);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
