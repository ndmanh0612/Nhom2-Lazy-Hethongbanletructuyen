using PhoneStore.BuildingBlocks.Domain;

namespace PhoneStore.Modules.Catalog.Domain.Entities;

/// <summary>
/// Sản phẩm trong flash sale: lặp lại mỗi ngày ở một khung giờ cố định (0h, 9h, 12h, 15h, 18h, 21h giờ Việt Nam).
/// Số suất bán của từng ngày nằm ở <see cref="FlashSaleCounter"/>.
/// </summary>
public class FlashSaleItem : BaseEntity<long>
{
    public long ProductVariantId { get; private set; }
    public int SlotHour { get; private set; }
    public long FlashPrice { get; private set; }
    public int Quota { get; private set; }
    public int PerUserLimit { get; private set; } = 1;
    public bool IsActive { get; private set; } = true;

    protected FlashSaleItem() { }

    public static FlashSaleItem Create(long productVariantId, int slotHour, long flashPrice, int quota, int perUserLimit)
    {
        var item = new FlashSaleItem { ProductVariantId = productVariantId, SlotHour = slotHour };
        item.Update(flashPrice, quota, perUserLimit, true);
        return item;
    }

    public void Update(long flashPrice, int quota, int perUserLimit, bool isActive)
    {
        FlashPrice = flashPrice;
        Quota = quota;
        PerUserLimit = perUserLimit;
        IsActive = isActive;
        Touch();
    }
}

/// <summary>Số suất đã bán của một sản phẩm flash sale trong một ngày (một lần diễn ra).</summary>
public class FlashSaleCounter : BaseEntity<long>
{
    public long FlashSaleItemId { get; private set; }
    public DateOnly SaleDate { get; private set; }
    public int Sold { get; set; }

    protected FlashSaleCounter() { }
}

/// <summary>Lịch sử giữ suất theo đơn hàng, dùng cho giới hạn mỗi người và hoàn suất khi huỷ đơn.</summary>
public class FlashSalePurchase : BaseEntity<long>
{
    public long FlashSaleItemId { get; private set; }
    public DateOnly SaleDate { get; private set; }
    public long UserId { get; private set; }
    public long OrderId { get; private set; }
    public int Quantity { get; private set; }

    protected FlashSalePurchase() { }

    public static FlashSalePurchase Create(long flashSaleItemId, DateOnly saleDate, long userId, long orderId, int quantity)
        => new() { FlashSaleItemId = flashSaleItemId, SaleDate = saleDate, UserId = userId, OrderId = orderId, Quantity = quantity };
}

/// <summary>"Nhắc tôi": người dùng đánh dấu sản phẩm flash sale muốn theo dõi khi tới khung giờ.</summary>
public class FlashSaleReminder : BaseEntity<long>
{
    public long UserId { get; private set; }
    public long FlashSaleItemId { get; private set; }

    protected FlashSaleReminder() { }

    public static FlashSaleReminder Create(long userId, long flashSaleItemId)
        => new() { UserId = userId, FlashSaleItemId = flashSaleItemId };
}
