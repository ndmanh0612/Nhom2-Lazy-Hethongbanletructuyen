using PhoneStore.BuildingBlocks.Domain;
using PhoneStore.BuildingBlocks.Exceptions;

namespace PhoneStore.Modules.Order.Domain.Entities;

public class Coupon : BaseEntity<long>
{
    public string Code { get; private set; } = string.Empty;
    public string DiscountType { get; private set; } = "PERCENT"; // PERCENT | FIXED
    public long DiscountValue { get; private set; }
    public long MinOrderAmount { get; private set; }
    public long? MaxDiscountAmount { get; private set; }
    public int? UsageLimit { get; private set; }
    public int UsedCount { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public bool IsActive { get; private set; } = true;

    protected Coupon() { }

    public static Coupon Create(
        string code,
        string discountType,
        long discountValue,
        long minOrderAmount = 0,
        long? maxDiscountAmount = null,
        int? usageLimit = null,
        DateTimeOffset? expiresAt = null)
    {
        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 32)
            throw new ValidationException("code", "Mã giảm giá phải từ 1 đến 32 ký tự.");

        var normalizedType = (discountType ?? string.Empty).Trim().ToUpperInvariant();
        if (normalizedType is not ("PERCENT" or "FIXED"))
            throw new ValidationException("discountType", "Loại giảm giá chỉ nhận PERCENT hoặc FIXED.");

        if (discountValue <= 0)
            throw new ValidationException("discountValue", "Giá trị giảm giá phải lớn hơn 0.");

        if (normalizedType == "PERCENT" && discountValue > 100)
            throw new ValidationException("discountValue", "Giảm giá theo phần trăm không được vượt quá 100%.");

        if (minOrderAmount < 0)
            throw new ValidationException("minOrderAmount", "Đơn tối thiểu không được âm.");

        if (maxDiscountAmount is <= 0)
            throw new ValidationException("maxDiscountAmount", "Mức giảm tối đa phải lớn hơn 0.");

        if (usageLimit is <= 0)
            throw new ValidationException("usageLimit", "Giới hạn lượt dùng phải lớn hơn 0.");

        var now = DateTimeOffset.UtcNow;
        return new Coupon
        {
            Code = normalizedCode,
            DiscountType = normalizedType,
            DiscountValue = discountValue,
            MinOrderAmount = minOrderAmount,
            MaxDiscountAmount = maxDiscountAmount,
            UsageLimit = usageLimit,
            UsedCount = 0,
            ExpiresAt = expiresAt,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public long CalculateDiscount(long subtotal, DateTimeOffset now)
    {
        if (!IsActive)
            throw new ValidationException("couponCode", "Mã giảm giá hiện đang tạm ngưng.");

        if (ExpiresAt.HasValue && ExpiresAt.Value <= now)
            throw new ValidationException("couponCode", "Mã giảm giá đã hết hạn sử dụng.");

        if (UsageLimit.HasValue && UsedCount >= UsageLimit.Value)
            throw new ValidationException("couponCode", "Mã giảm giá đã hết lượt sử dụng.");

        if (subtotal < MinOrderAmount)
            throw new ValidationException("couponCode", $"Đơn hàng tối thiểu {MinOrderAmount:N0} đ để áp dụng mã này.");

        var discount = DiscountType == "PERCENT"
            ? (subtotal * DiscountValue) / 100
            : DiscountValue;

        if (MaxDiscountAmount.HasValue && discount > MaxDiscountAmount.Value)
            discount = MaxDiscountAmount.Value;

        return Math.Clamp(discount, 0, subtotal);
    }

    public void ConsumeOne(DateTimeOffset now)
    {
        if (UsageLimit.HasValue && UsedCount >= UsageLimit.Value)
            throw new ConflictException("Mã giảm giá đã hết lượt sử dụng.", "COUPON_EXHAUSTED");

        UsedCount++;
        UpdatedAt = now;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
