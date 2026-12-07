using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.Api.Seeding;

/// <summary>
/// Nạp lịch flash sale mẫu cho demo: rải các phiên bản đang bán vào 6 khung giờ trong ngày.
/// Idempotent: chỉ chạy khi chưa có sản phẩm flash sale nào. Bật bằng Database:AutoSeedFlashSale.
/// </summary>
public static class FlashSaleSeeder
{
    private const int ItemsPerSlot = 4;

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        if (await db.FlashSaleItems.AnyAsync(cancellationToken))
        {
            return;
        }

        var variants = await (
            from v in db.ProductVariants.AsNoTracking()
            join p in db.Products.AsNoTracking() on v.ProductId equals p.Id
            where v.IsActive && p.IsActive && v.Price >= 1_000_000
            orderby v.Id
            select new { v.Id, v.Price })
            .ToListAsync(cancellationToken);

        var slots = FlashSaleSchedule.SlotHours;
        var slotCounts = new int[slots.Length];

        for (var i = 0; i < variants.Count; i++)
        {
            var slotIndex = i % slots.Length;
            if (slotCounts[slotIndex] >= ItemsPerSlot)
            {
                continue;
            }

            slotCounts[slotIndex]++;
            var discountPercent = 15 + (i * 7) % 16; // 15% - 30%
            var flashPrice = variants[i].Price * (100 - discountPercent) / 100 / 1000 * 1000;
            var quota = 20 + (i * 13) % 31; // 20 - 50 suất

            db.FlashSaleItems.Add(FlashSaleItem.Create(variants[i].Id, slots[slotIndex], flashPrice, quota, perUserLimit: 1));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
