using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;

namespace PhoneStore.Modules.Catalog.Application.Services;

public record FlashSlotDto(int Hour, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Status);

public record FlashSaleItemDto(
    long Id,
    long ProductId,
    long ProductVariantId,
    string ProductName,
    string VariantLabel,
    string? ImageUrl,
    long FlashPrice,
    long OriginalPrice,
    int DiscountPercent,
    int Quota,
    int Sold,
    int PerUserLimit,
    bool SoldOut,
    bool IsReminded);

public record FlashSaleDto(
    DateTimeOffset ServerNow,
    FlashSlotDto Selected,
    IReadOnlyList<FlashSlotDto> Slots,
    IReadOnlyList<FlashSaleItemDto> Items);

public record FlashSaleAdminItemDto(
    long Id,
    long ProductVariantId,
    string Sku,
    string ProductName,
    int SlotHour,
    long FlashPrice,
    int Quota,
    int PerUserLimit,
    bool IsActive);

public record UpsertFlashSaleItemRequest(
    long ProductVariantId,
    int SlotHour,
    long FlashPrice,
    int Quota,
    int PerUserLimit = 1,
    bool IsActive = true);

public interface IFlashSaleService
{
    Task<FlashSaleDto> GetAsync(int? slotHour, long? userId, CancellationToken ct = default);
    Task SetReminderAsync(long userId, long itemId, bool enabled, CancellationToken ct = default);
    Task<IReadOnlyList<FlashSaleAdminItemDto>> GetAdminItemsAsync(CancellationToken ct = default);
    Task<FlashSaleAdminItemDto> CreateAsync(UpsertFlashSaleItemRequest request, CancellationToken ct = default);
    Task<FlashSaleAdminItemDto> UpdateAsync(long itemId, UpsertFlashSaleItemRequest request, CancellationToken ct = default);
    Task DeleteAsync(long itemId, CancellationToken ct = default);
}

public class FlashSaleService : IFlashSaleService
{
    /// <summary>Số khung hiển thị: khung đang diễn ra + các khung sắp tới.</summary>
    private const int VisibleSlots = 5;

    private readonly CatalogDbContext _db;

    public FlashSaleService(CatalogDbContext db) => _db = db;

    public async Task<FlashSaleDto> GetAsync(int? slotHour, long? userId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var current = FlashSaleSchedule.Current(now);

        var occurrences = new List<FlashSaleSchedule.Occurrence> { current };
        while (occurrences.Count < VisibleSlots)
        {
            occurrences.Add(FlashSaleSchedule.Next(occurrences[^1]));
        }

        var selected = slotHour is null
            ? current
            : occurrences.FirstOrDefault(o => o.SlotHour == slotHour)
                ?? throw new ValidationException("slot", "Khung giờ không hợp lệ hoặc chưa mở hiển thị.");

        var slots = occurrences
            .Select(o => new FlashSlotDto(o.SlotHour, o.StartsAt, o.EndsAt, o == current ? "ONGOING" : "UPCOMING"))
            .ToList();

        var rows = await (
            from f in _db.FlashSaleItems.AsNoTracking()
            join v in _db.ProductVariants.AsNoTracking() on f.ProductVariantId equals v.Id
            join p in _db.Products.AsNoTracking() on v.ProductId equals p.Id
            where f.SlotHour == selected.SlotHour && f.IsActive && v.IsActive && p.IsActive
            select new { Item = f, Variant = v, ProductName = p.Name })
            .ToListAsync(ct);

        var itemIds = rows.Select(r => r.Item.Id).ToList();
        var productIds = rows.Select(r => r.Variant.ProductId).Distinct().ToList();

        var sold = await _db.FlashSaleCounters.AsNoTracking()
            .Where(c => c.SaleDate == selected.SaleDate && itemIds.Contains(c.FlashSaleItemId))
            .ToDictionaryAsync(c => c.FlashSaleItemId, c => c.Sold, ct);

        var images = (await _db.ProductImages.AsNoTracking()
                .Where(i => productIds.Contains(i.ProductId))
                .OrderBy(i => i.SortOrder)
                .ToListAsync(ct))
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.First().ImageUrl);

        var reminded = userId is null
            ? new HashSet<long>()
            : (await _db.FlashSaleReminders.AsNoTracking()
                .Where(r => r.UserId == userId && itemIds.Contains(r.FlashSaleItemId))
                .Select(r => r.FlashSaleItemId)
                .ToListAsync(ct)).ToHashSet();

        var items = rows
            .Select(r =>
            {
                var soldCount = sold.GetValueOrDefault(r.Item.Id);
                var original = r.Variant.Price;
                var discount = original > 0
                    ? (int)Math.Round((original - r.Item.FlashPrice) * 100.0 / original)
                    : 0;
                return new FlashSaleItemDto(
                    r.Item.Id,
                    r.Variant.ProductId,
                    r.Variant.Id,
                    r.ProductName,
                    $"{r.Variant.Color} {r.Variant.Capacity}".Trim(),
                    r.Variant.ImageUrl ?? images.GetValueOrDefault(r.Variant.ProductId),
                    r.Item.FlashPrice,
                    original,
                    Math.Max(0, discount),
                    r.Item.Quota,
                    Math.Min(soldCount, r.Item.Quota),
                    r.Item.PerUserLimit,
                    soldCount >= r.Item.Quota,
                    reminded.Contains(r.Item.Id));
            })
            .OrderByDescending(i => i.DiscountPercent)
            .ThenBy(i => i.ProductName)
            .ToList();

        var selectedDto = slots.First(s => s.Hour == selected.SlotHour);
        return new FlashSaleDto(now, selectedDto, slots, items);
    }

    public async Task SetReminderAsync(long userId, long itemId, bool enabled, CancellationToken ct = default)
    {
        var exists = await _db.FlashSaleItems.AnyAsync(f => f.Id == itemId && f.IsActive, ct);
        if (!exists)
        {
            throw new NotFoundException("Không tìm thấy sản phẩm flash sale.", "FLASH_SALE_ITEM_NOT_FOUND");
        }

        var reminder = await _db.FlashSaleReminders
            .FirstOrDefaultAsync(r => r.UserId == userId && r.FlashSaleItemId == itemId, ct);

        if (enabled && reminder is null)
        {
            _db.FlashSaleReminders.Add(FlashSaleReminder.Create(userId, itemId));
            await _db.SaveChangesAsync(ct);
        }
        else if (!enabled && reminder is not null)
        {
            _db.FlashSaleReminders.Remove(reminder);
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<FlashSaleAdminItemDto>> GetAdminItemsAsync(CancellationToken ct = default)
    {
        return await (
            from f in _db.FlashSaleItems.AsNoTracking()
            join v in _db.ProductVariants.AsNoTracking() on f.ProductVariantId equals v.Id
            join p in _db.Products.AsNoTracking() on v.ProductId equals p.Id
            orderby f.SlotHour, f.Id
            select new FlashSaleAdminItemDto(f.Id, v.Id, v.Sku, p.Name, f.SlotHour, f.FlashPrice, f.Quota, f.PerUserLimit, f.IsActive))
            .ToListAsync(ct);
    }

    public async Task<FlashSaleAdminItemDto> CreateAsync(UpsertFlashSaleItemRequest request, CancellationToken ct = default)
    {
        if (!FlashSaleSchedule.IsValidSlot(request.SlotHour))
        {
            throw new ValidationException("slotHour", "Khung giờ chỉ nhận 0, 9, 12, 15, 18 hoặc 21.");
        }

        var variant = await _db.ProductVariants.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == request.ProductVariantId, ct)
            ?? throw new NotFoundException("Không tìm thấy phiên bản sản phẩm.", "PRODUCT_VARIANT_NOT_FOUND");

        ValidateNumbers(request, variant.Price);

        if (await _db.FlashSaleItems.AnyAsync(
                f => f.ProductVariantId == request.ProductVariantId && f.SlotHour == request.SlotHour, ct))
        {
            throw new ConflictException("Phiên bản này đã có trong khung giờ đó.", "FLASH_SALE_ITEM_EXISTS");
        }

        var item = FlashSaleItem.Create(request.ProductVariantId, request.SlotHour, request.FlashPrice, request.Quota, request.PerUserLimit);
        _db.FlashSaleItems.Add(item);
        await _db.SaveChangesAsync(ct);
        return await ToAdminDtoAsync(item.Id, ct);
    }

    public async Task<FlashSaleAdminItemDto> UpdateAsync(long itemId, UpsertFlashSaleItemRequest request, CancellationToken ct = default)
    {
        var item = await _db.FlashSaleItems.FirstOrDefaultAsync(f => f.Id == itemId, ct)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm flash sale.", "FLASH_SALE_ITEM_NOT_FOUND");

        var price = await _db.ProductVariants.AsNoTracking()
            .Where(v => v.Id == item.ProductVariantId)
            .Select(v => v.Price)
            .FirstAsync(ct);

        ValidateNumbers(request, price);
        item.Update(request.FlashPrice, request.Quota, request.PerUserLimit, request.IsActive);
        await _db.SaveChangesAsync(ct);
        return await ToAdminDtoAsync(item.Id, ct);
    }

    public async Task DeleteAsync(long itemId, CancellationToken ct = default)
    {
        var item = await _db.FlashSaleItems.FirstOrDefaultAsync(f => f.Id == itemId, ct)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm flash sale.", "FLASH_SALE_ITEM_NOT_FOUND");

        // Đã có người mua thì chỉ tắt để giữ lịch sử đối soát; chưa có thì xoá hẳn.
        var hasPurchases = await _db.FlashSalePurchases.AnyAsync(p => p.FlashSaleItemId == itemId, ct);
        if (hasPurchases)
        {
            item.Update(item.FlashPrice, item.Quota, item.PerUserLimit, false);
        }
        else
        {
            _db.FlashSaleItems.Remove(item);
        }

        await _db.SaveChangesAsync(ct);
    }

    private static void ValidateNumbers(UpsertFlashSaleItemRequest request, long normalPrice)
    {
        if (request.FlashPrice < 0 || request.FlashPrice >= normalPrice)
        {
            throw new ValidationException("flashPrice", "Giá flash sale phải lớn hơn hoặc bằng 0 và thấp hơn giá bán thường.");
        }

        if (request.Quota < 1)
        {
            throw new ValidationException("quota", "Số suất phải lớn hơn 0.");
        }

        if (request.PerUserLimit < 1 || request.PerUserLimit > request.Quota)
        {
            throw new ValidationException("perUserLimit", "Giới hạn mỗi người phải từ 1 đến số suất.");
        }
    }

    private async Task<FlashSaleAdminItemDto> ToAdminDtoAsync(long itemId, CancellationToken ct)
    {
        return await (
            from f in _db.FlashSaleItems.AsNoTracking()
            join v in _db.ProductVariants.AsNoTracking() on f.ProductVariantId equals v.Id
            join p in _db.Products.AsNoTracking() on v.ProductId equals p.Id
            where f.Id == itemId
            select new FlashSaleAdminItemDto(f.Id, v.Id, v.Sku, p.Name, f.SlotHour, f.FlashPrice, f.Quota, f.PerUserLimit, f.IsActive))
            .FirstAsync(ct);
    }
}
