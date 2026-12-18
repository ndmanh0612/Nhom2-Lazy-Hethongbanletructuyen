using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Domain;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Application.Services;

public interface ICouponService
{
    Task<Result<IReadOnlyList<CouponDto>>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Result<CouponDto>> CreateAsync(CreateCouponRequest request, CancellationToken cancellationToken = default);
    Task<Result<CouponDto>> ToggleAsync(long couponId, CancellationToken cancellationToken = default);
    Task<Result<CouponPreviewDto>> PreviewAsync(PreviewCouponRequest request, CancellationToken cancellationToken = default);
    Task ApplyToOrderAsync(string couponCode, OrderEntity order, CancellationToken cancellationToken = default);
}

public sealed class CouponService(OrderDbContext dbContext) : ICouponService
{
    public async Task<Result<IReadOnlyList<CouponDto>>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await dbContext.Coupons
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => ToDto(c))
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<CouponDto>>(items);
    }

    public async Task<Result<CouponDto>> CreateAsync(CreateCouponRequest request, CancellationToken cancellationToken = default)
    {
        var normalized = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (await dbContext.Coupons.AnyAsync(c => c.Code == normalized, cancellationToken))
            throw new ConflictException($"Mã giảm giá \"{normalized}\" đã tồn tại.", "COUPON_EXISTS");

        var coupon = Coupon.Create(
            normalized,
            request.DiscountType,
            request.DiscountValue,
            request.MinOrderAmount,
            request.MaxDiscountAmount,
            request.UsageLimit,
            request.ExpiresAt);

        dbContext.Coupons.Add(coupon);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(ToDto(coupon));
    }

    public async Task<Result<CouponDto>> ToggleAsync(long couponId, CancellationToken cancellationToken = default)
    {
        var coupon = await dbContext.Coupons.SingleOrDefaultAsync(c => c.Id == couponId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy mã giảm giá.", "COUPON_NOT_FOUND");

        coupon.SetActive(!coupon.IsActive);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(ToDto(coupon));
    }

    public async Task<Result<CouponPreviewDto>> PreviewAsync(PreviewCouponRequest request, CancellationToken cancellationToken = default)
    {
        var normalized = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ValidationException("code", "Vui lòng nhập mã giảm giá.");
        if (request.Subtotal <= 0)
            throw new ValidationException("subtotal", "Tổng tiền hàng phải lớn hơn 0.");

        var coupon = await dbContext.Coupons.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Code == normalized, cancellationToken)
            ?? throw new ValidationException("couponCode", "Mã giảm giá không tồn tại.");

        var discount = coupon.CalculateDiscount(request.Subtotal, DateTimeOffset.UtcNow);
        var shippingFee = request.Subtotal >= OrderEntity.FreeShippingThreshold ? 0 : OrderEntity.StandardShippingFee;
        var total = Math.Max(0, request.Subtotal - discount) + shippingFee;
        return Result.Success(new CouponPreviewDto(coupon.Code, discount, shippingFee, total));
    }

    public async Task ApplyToOrderAsync(string couponCode, OrderEntity order, CancellationToken cancellationToken = default)
    {
        var normalized = couponCode.Trim().ToUpperInvariant();
        var coupon = await dbContext.Coupons
            .SingleOrDefaultAsync(c => c.Code == normalized, cancellationToken)
            ?? throw new ValidationException("couponCode", "Mã giảm giá không tồn tại.");

        var now = DateTimeOffset.UtcNow;
        var discount = coupon.CalculateDiscount(order.Subtotal, now);
        coupon.ConsumeOne(now);
        order.ApplyCoupon(coupon.Code, discount);
    }

    private static CouponDto ToDto(Coupon c) => new(
        c.Id, c.Code, c.DiscountType, c.DiscountValue, c.MinOrderAmount,
        c.MaxDiscountAmount, c.UsageLimit, c.UsedCount, c.ExpiresAt, c.IsActive, c.CreatedAt);
}
