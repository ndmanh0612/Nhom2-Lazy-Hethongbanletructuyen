namespace PhoneStore.BuildingBlocks.Contracts.Catalog;

/// <summary>Một dòng flash sale cần giữ suất khi checkout.</summary>
public record FlashSaleReserveItem(long FlashSaleItemId, int Quantity);

public record FlashSaleReserveResult(bool Success, string? Message = null)
{
    public static FlashSaleReserveResult Ok() => new(true);
    public static FlashSaleReserveResult Fail(string message) => new(false, message);
}

/// <summary>
/// Contract để Order giữ / hoàn suất flash sale (Catalog sở hữu dữ liệu flash sale).
/// Việc giữ suất khoá dòng bộ đếm nên hai người cùng mua suất cuối chỉ một người thành công.
/// </summary>
public interface IFlashSaleContract
{
    Task<FlashSaleReserveResult> TryReserveAsync(
        long userId,
        long orderId,
        IReadOnlyCollection<FlashSaleReserveItem> items,
        CancellationToken cancellationToken = default);

    /// <summary>Hoàn suất đã giữ cho đơn (khi đơn bị huỷ / giao thất bại).</summary>
    Task ReleaseByOrderAsync(long orderId, CancellationToken cancellationToken = default);
}
