using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Contracts.Inventory;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Cart.Application.Services;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Cart.Infrastructure.Repositories;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Application.Services;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;
using Xunit;
using CartEntity = PhoneStore.Modules.Cart.Domain.Entities.Cart;

namespace PhoneStore.UnitTests;

public class CouponTests
{
    private sealed class Pricing : IProductPricingContract
    {
        public Task<ProductVariantPricing?> GetVariantPricingAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<ProductVariantPricing?>(new(id, 1, "iPhone 16", $"SKU-{id}", 20_000_000, 50, true));
    }

    private sealed class Inventory : IInventoryContract
    {
        public Task<bool> TryReserveStockAsync(IReadOnlyCollection<StockChangeItem> items, long? orderId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task RestoreStockAsync(IReadOnlyCollection<StockChangeItem> items, long? orderId = null, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<LowStockItemDto>> GetLowStockAsync(int threshold = 10, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<LowStockItemDto>>([]);
    }

    private sealed class Transaction : ICheckoutTransaction
    {
        public Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default) => operation();
    }

    [Fact]
    public async Task Create_and_checkout_with_percent_coupon_applies_discount_and_increments_usage()
    {
        await using var carts = new CartDbContext(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var cart = CartEntity.Create(50);
        cart.AddItem(101, "iPhone 16", "SKU-101", 20_000_000, 1);
        carts.Carts.Add(cart);
        await carts.SaveChangesAsync();

        var couponService = new CouponService(orders);
        var created = (await couponService.CreateAsync(new CreateCouponRequest(
            "sale10",
            "PERCENT",
            10,
            MinOrderAmount: 5_000_000,
            MaxDiscountAmount: 1_500_000,
            UsageLimit: 5))).Value;

        created.Code.Should().Be("SALE10");

        var preview = (await couponService.PreviewAsync(new PreviewCouponRequest("sale10", 20_000_000))).Value;
        preview.DiscountAmount.Should().Be(1_500_000);
        preview.TotalAmount.Should().Be(18_500_000);

        var orderService = new OrderService(
            new OrderRepository(orders),
            new CartContract(new CartRepository(carts)),
            new Pricing(),
            new Inventory(),
            null!,
            new Transaction(),
            null!,
            Options.Create(new BankTransferOptions()),
            couponService: couponService);

        var order = (await orderService.CheckoutAsync(50, new CheckoutRequest(
            "Nguyễn Văn A", "0912345678", "Hà Nội", null, CouponCode: "sale10"))).Value;

        order.CouponCode.Should().Be("SALE10");
        order.DiscountAmount.Should().Be(1_500_000);
        order.TotalAmount.Should().Be(18_500_000);

        var coupons = (await couponService.GetAllAsync()).Value;
        coupons.Should().ContainSingle().Which.UsedCount.Should().Be(1);
    }

    [Fact]
    public async Task Inactive_or_below_min_order_coupon_throws_validation_exception()
    {
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var couponService = new CouponService(orders);

        var created = (await couponService.CreateAsync(new CreateCouponRequest("VIP200", "FIXED", 200_000, MinOrderAmount: 10_000_000))).Value;

        await Assert.ThrowsAsync<ValidationException>(() =>
            couponService.PreviewAsync(new PreviewCouponRequest("VIP200", 5_000_000)));

        await couponService.ToggleAsync(created.Id);

        await Assert.ThrowsAsync<ValidationException>(() =>
            couponService.PreviewAsync(new PreviewCouponRequest("VIP200", 15_000_000)));
    }
}
