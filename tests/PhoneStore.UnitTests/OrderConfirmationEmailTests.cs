using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.BuildingBlocks.Contracts.Inventory;
using PhoneStore.Modules.Cart.Application.Services;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Cart.Infrastructure.Repositories;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Application.Services;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;
using PhoneStore.Modules.Order.Infrastructure.Services;
using Xunit;
using CartEntity = PhoneStore.Modules.Cart.Domain.Entities.Cart;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.UnitTests;

public class OrderConfirmationEmailTests
{
    private sealed class Pricing : IProductPricingContract
    {
        public Task<ProductVariantPricing?> GetVariantPricingAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<ProductVariantPricing?>(new(id, 1, "iPhone 16 Pro", $"SKU-{id}", 25_000_000, 50, true));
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

    private sealed class FakeCustomerContact(CustomerContactDto? contact) : ICustomerContactContract
    {
        public Task<CustomerContactDto?> GetCustomerContactAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult(contact);
    }

    private sealed class RecordingEmailSender(bool isConfigured = true, bool shouldThrow = false) : IOrderConfirmationEmailSender
    {
        public bool IsConfigured { get; } = isConfigured;
        public List<(string Email, string FullName, OrderEntity Order)> Sent { get; } = [];
        public List<(string Email, string FullName, OrderEntity Order, string? Note)> StatusSent { get; } = [];

        public Task SendAsync(string email, string fullName, OrderEntity order, CancellationToken cancellationToken = default)
        {
            if (shouldThrow)
                throw new InvalidOperationException("SMTP unavailable");
            Sent.Add((email, fullName, order));
            return Task.CompletedTask;
        }

        public Task SendStatusChangedAsync(string email, string fullName, OrderEntity order, string? note = null, CancellationToken cancellationToken = default)
        {
            if (shouldThrow)
                throw new InvalidOperationException("SMTP unavailable");
            StatusSent.Add((email, fullName, order, note));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task CheckoutAsync_sends_confirmation_email_when_smtp_configured()
    {
        await using var carts = new CartDbContext(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cart = CartEntity.Create(42);
        cart.AddItem(101, "iPhone 16 Pro", "SKU-101", 25_000_000, 1);
        carts.Carts.Add(cart);
        await carts.SaveChangesAsync();

        var sender = new RecordingEmailSender();
        var service = new OrderService(
            new OrderRepository(orders),
            new CartContract(new CartRepository(carts)),
            new Pricing(),
            new Inventory(),
            null!,
            new Transaction(),
            null!,
            Options.Create(new BankTransferOptions()),
            new FakeCustomerContact(new CustomerContactDto(42, "khach@example.com", "Nguyễn Văn A")),
            sender);

        var result = (await service.CheckoutAsync(42, new CheckoutRequest("Nguyễn Văn A", "0912345678", "123 Lê Lợi", null))).Value;

        sender.Sent.Should().ContainSingle();
        sender.Sent[0].Email.Should().Be("khach@example.com");
        sender.Sent[0].FullName.Should().Be("Nguyễn Văn A");
        sender.Sent[0].Order.OrderNumber.Should().Be(result.OrderNumber);
        sender.Sent[0].Order.TotalAmount.Should().Be(25_000_000);
    }

    [Fact]
    public async Task CheckoutAsync_succeeds_even_when_email_sender_throws()
    {
        await using var carts = new CartDbContext(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cart = CartEntity.Create(43);
        cart.AddItem(101, "iPhone 16 Pro", "SKU-101", 25_000_000, 1);
        carts.Carts.Add(cart);
        await carts.SaveChangesAsync();

        var sender = new RecordingEmailSender(isConfigured: true, shouldThrow: true);
        var service = new OrderService(
            new OrderRepository(orders),
            new CartContract(new CartRepository(carts)),
            new Pricing(),
            new Inventory(),
            null!,
            new Transaction(),
            null!,
            Options.Create(new BankTransferOptions()),
            new FakeCustomerContact(new CustomerContactDto(43, "khach@example.com", "Nguyễn Văn B")),
            sender);

        var result = (await service.CheckoutAsync(43, new CheckoutRequest("Nguyễn Văn B", "0912345678", "123 Lê Lợi", null))).Value;

        result.OrderNumber.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void BuildHtmlBody_encodes_html_and_includes_order_details()
    {
        var order = OrderEntity.Create(
            "ORD-20261218-0001",
            1,
            "Người nhận <script>",
            "0912345678",
            "Hà Nội",
            "Giao giờ hành chính",
            [new(1, "iPhone 16 Pro", "SKU-1", 25_000_000, 1)],
            null);

        var html = SmtpOrderConfirmationEmailSender.BuildHtmlBody("Khách hàng", order);

        html.Should().Contain("ORD-20261218-0001");
        html.Should().Contain("iPhone 16 Pro");
        html.Should().NotContain("<script>");
        html.Should().Contain("&lt;script&gt;");
    }

    [Fact]
    public async Task Confirm_and_ship_send_status_change_emails()
    {
        await using var orders = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var order = OrderEntity.Create(
            "ORD-20261218-0002",
            44,
            "Nguyễn Văn C",
            "0912345678",
            "Hà Nội",
            null,
            [new(1, "iPhone 16 Pro", "SKU-1", 25_000_000, 1)],
            null);
        orders.Orders.Add(order);
        await orders.SaveChangesAsync();

        var sender = new RecordingEmailSender();
        var service = new OrderService(
            new OrderRepository(orders),
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            Options.Create(new BankTransferOptions()),
            new FakeCustomerContact(new CustomerContactDto(44, "khachc@example.com", "Nguyễn Văn C")),
            sender);

        await service.ConfirmOrderAsync(order.Id, 1, new ConfirmOrderRequest("Đã xác nhận"));
        await service.ShipOrderAsync(order.Id, 1, new ShipOrderRequest("GHN", "GHN123456", "Đang giao"));

        sender.StatusSent.Should().HaveCount(2);
        sender.StatusSent[0].Email.Should().Be("khachc@example.com");
        sender.StatusSent[0].Note.Should().Be("Đã xác nhận");
        sender.StatusSent[1].Order.TrackingNumber.Should().Be("GHN123456");

        var html = SmtpOrderConfirmationEmailSender.BuildStatusHtmlBody("Nguyễn Văn C", order, "Đang giao");
        System.Net.WebUtility.HtmlDecode(html).Should().Contain("Đang giao hàng");
        html.Should().Contain("GHN123456");
    }
}
