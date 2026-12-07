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

public class SelectedCheckoutTests
{
    private sealed class Pricing : IProductPricingContract
    {
        public Task<ProductVariantPricing?> GetVariantPricingAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<ProductVariantPricing?>(new(id, 1, "Phone", $"SKU-{id}", 9000000, 50, true));
    }
    private sealed class Inventory : IInventoryContract
    {
        public List<StockChangeItem> Reserved { get; } = [];
        public Task<bool> TryReserveStockAsync(IReadOnlyCollection<StockChangeItem> items, long? orderId = null, CancellationToken cancellationToken = default)
        { Reserved.AddRange(items); return Task.FromResult(true); }
        public Task RestoreStockAsync(IReadOnlyCollection<StockChangeItem> items, long? orderId = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<LowStockItemDto>> GetLowStockAsync(int threshold = 10, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LowStockItemDto>>([]);
    }
    private sealed class Transaction : ICheckoutTransaction
    {
        public Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default) => operation();
    }

    [Fact]
    public async Task Checkout_only_selected_items_reprices_and_preserves_unselected_cart()
    {
        await using var carts = new CartDbContext(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cart = CartEntity.Create(9);
        cart.AddItem(101, "Phone", "PHONE", 1, 1);
        cart.AddItem(102, "Watch", "WATCH", 3000000, 2);
        carts.Carts.Add(cart); await carts.SaveChangesAsync();
        var selectedId = cart.Items.Single(item => item.ProductVariantId == 101).Id;
        var inventory = new Inventory();
        var service = new OrderService(new OrderRepository(orders), new CartContract(new CartRepository(carts)), new Pricing(), inventory,
            null!, new Transaction(), null!, Options.Create(new BankTransferOptions()));
        var request = new CheckoutRequest("Nguyễn Văn A", "0912345678", "Hà Nội", null, CartItemIds: [selectedId]);
        var result = (await service.CheckoutAsync(9, request)).Value;
        result.Items.Should().ContainSingle().Which.ProductVariantId.Should().Be(101);
        result.Subtotal.Should().Be(9000000);
        result.ShippingFee.Should().Be(30000);
        inventory.Reserved.Should().ContainSingle().Which.ProductVariantId.Should().Be(101);
        var remaining = await new CartRepository(carts).GetActiveCartByUserAsync(9);
        remaining.Should().NotBeNull(); remaining!.Id.Should().NotBe(cart.Id);
        remaining.Items.Should().ContainSingle().Which.ProductVariantId.Should().Be(102);
        remaining.Items.Single().Quantity.Should().Be(2);
        cart.Items.Should().ContainSingle().Which.ProductVariantId.Should().Be(101);
        await Assert.ThrowsAsync<ValidationException>(() => service.CheckoutAsync(9, request));
        (await orders.Orders.CountAsync()).Should().Be(1);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    public async Task Invalid_selection_does_not_create_order_or_change_cart(string scenario)
    {
        await using var carts = new CartDbContext(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cart = CartEntity.Create(9); cart.AddItem(101, "Phone", "PHONE", 100000, 1);
        carts.Carts.Add(cart); await carts.SaveChangesAsync();
        var id = cart.Items.Single().Id;
        long[] ids = scenario switch { "empty" => [], "unknown" => [long.MaxValue], _ => [id, id] };
        var inventory = new Inventory();
        var service = new OrderService(new OrderRepository(orders), new CartContract(new CartRepository(carts)), new Pricing(), inventory,
            null!, new Transaction(), null!, Options.Create(new BankTransferOptions()));
        await Assert.ThrowsAsync<ValidationException>(() => service.CheckoutAsync(9, new CheckoutRequest("Test", "0912345678", "Hà Nội", null, CartItemIds: ids)));
        (await orders.Orders.CountAsync()).Should().Be(0);
        inventory.Reserved.Should().BeEmpty(); cart.Items.Should().ContainSingle();
    }
}
