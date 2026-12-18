using PhoneStore.Modules.Order.Domain.Enums;

namespace PhoneStore.Modules.Order.Application.DTOs;

public record OrderItemDto(
    long Id,
    long ProductVariantId,
    string ProductName,
    string Sku,
    long UnitPrice,
    int Quantity,
    long Subtotal);

public record OrderStatusHistoryDto(
    long Id,
    string? FromStatus,
    string ToStatus,
    string? Note,
    DateTimeOffset ChangedAt,
    long? ChangedBy = null);

public record OrderDto(
    long Id,
    string OrderNumber,
    long CustomerId,
    string Status,
    string PaymentMethod,
    long Subtotal,
    long ShippingFee,
    long TotalAmount,
    string ReceiverName,
    string ReceiverPhone,
    string ShippingAddress,
    string? Note,
    string? CancelReason,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? DeliveredAt,
    // FR-10 / FR-11: thong tin van chuyen va thu tien COD.
    string? Carrier,
    string? TrackingNumber,
    long? CollectedAmount,
    DateTimeOffset? CollectedAt,
    IReadOnlyList<OrderItemDto> Items,
    DateTimeOffset CreatedAt,
    string PaymentStatus = "UNPAID",
    string? CouponCode = null,
    long DiscountAmount = 0);

public record OrderDetailDto(
    long Id,
    string OrderNumber,
    long CustomerId,
    string Status,
    string PaymentMethod,
    long Subtotal,
    long ShippingFee,
    long TotalAmount,
    string ReceiverName,
    string ReceiverPhone,
    string ShippingAddress,
    string? Note,
    string? CancelReason,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? DeliveredAt,
    // FR-10 / FR-11: thong tin van chuyen va thu tien COD.
    string? Carrier,
    string? TrackingNumber,
    long? CollectedAmount,
    DateTimeOffset? CollectedAt,
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<OrderStatusHistoryDto> StatusHistories,
    DateTimeOffset CreatedAt,
    string PaymentStatus = "UNPAID",
    string? CouponCode = null,
    long DiscountAmount = 0);

/// <summary>
/// FR-07: Thông tin người nhận cho đơn hàng COD.
/// Validation được thực hiện bằng FluentValidation (CheckoutRequestValidator).
/// </summary>
public record CheckoutRequest(
    string ReceiverName,
    string ReceiverPhone,
    string ShippingAddress,
    string? Note,
    string PaymentMethod = "COD",
    IReadOnlyList<long>? CartItemIds = null,
    string? CouponCode = null);

public record CouponDto(
    long Id,
    string Code,
    string DiscountType,
    long DiscountValue,
    long MinOrderAmount,
    long? MaxDiscountAmount,
    int? UsageLimit,
    int UsedCount,
    DateTimeOffset? ExpiresAt,
    bool IsActive,
    DateTimeOffset CreatedAt);

public record CreateCouponRequest(
    string Code,
    string DiscountType,
    long DiscountValue,
    long MinOrderAmount = 0,
    long? MaxDiscountAmount = null,
    int? UsageLimit = null,
    DateTimeOffset? ExpiresAt = null);

public record PreviewCouponRequest(string Code, long Subtotal);

public record CouponPreviewDto(string Code, long DiscountAmount, long ShippingFee, long TotalAmount);

/// <summary>
/// FR-09: Lý do hủy đơn. Validation bằng CancelOrderRequestValidator.
/// </summary>
public record CancelOrderRequest(
    string Reason);

/// <summary>
/// FR-08: Bộ lọc và tham số phân trang danh sách đơn hàng.
/// Validation bằng OrderFilterQueryValidator.
/// </summary>
public record OrderFilterQuery(
    OrderStatus? Status,
    DateTimeOffset? FromDate,
    DateTimeOffset? ToDate,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// FR-10 (N2LHTBLTT-27): Xác nhận đơn và chuyển sang trạng thái giao hàng.
/// </summary>
public record ConfirmOrderRequest(string? Note);

/// <summary>
/// FR-10 (N2LHTBLTT-27): Bàn giao cho đơn vị vận chuyển — trạng thái SHIPPING.
/// </summary>
public record ShipOrderRequest(string? Carrier, string? TrackingNumber, string? Note);

/// <summary>
/// FR-11 (N2LHTBLTT-28): Giao hàng thành công — thu tiền COD.
/// </summary>
public record DeliverOrderRequest(long CollectedAmount, string? Note);

/// <summary>
/// FR-11 (N2LHTBLTT-28): Giao hàng thất bại — giao lại hoặc huỷ.
/// </summary>
public record DeliveryFailedRequest(string Reason, bool CancelOrder);

/// <summary>
/// FR-11 (N2LHTBLTT-28): Đơn hàng đã thu COD — thống kê tiền mặt đã thu.
/// </summary>
public record CodCollectionDto(
    long OrderId,
    string OrderNumber,
    long TotalAmount,
    long CollectedAmount,
    DateTimeOffset CollectedAt);
