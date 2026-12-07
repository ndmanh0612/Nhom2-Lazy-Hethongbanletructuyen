using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Application.Services;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Domain.Enums;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;
using Xunit;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.UnitTests;

public class CodOrderQueueTests
{
    [Fact]
    public async Task Cod_queue_excludes_qr_filters_status_and_paginates_with_items()
    {
        await using var db = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        OrderEntity NewOrder(string number) => OrderEntity.Create(number, 1, "Khách hàng", "0912345678", "Hà Nội", null,
            [new OrderItemDraft(1, "Galaxy S24", "S24-BLACK", 100000, 1)]);
        var pending1 = NewOrder("COD-1");
        var pending2 = NewOrder("COD-2");
        var confirmed = NewOrder("COD-3"); confirmed.Confirm(null);
        var qr = NewOrder("QR-1"); qr.UseQrPayment("Test", "970422", "0123456789", "TEST");
        db.Orders.AddRange(pending1, pending2, confirmed, qr);
        await db.SaveChangesAsync();
        var service = new OrderService(new OrderRepository(db), null!, null!, null!, null!, null!, null!, Options.Create(new BankTransferOptions()));
        var query = new OrderFilterQuery(OrderStatus.PENDING, null, null, 1, 1);
        var first = (await service.GetCodOrdersAsync(query)).Value;
        var second = (await service.GetCodOrdersAsync(query with { Page = 2 })).Value;
        first.TotalCount.Should().Be(2);
        first.HasNextPage.Should().BeTrue();
        first.Items.Single().PaymentMethod.Should().Be("COD");
        first.Items.Single().Items.Single().Sku.Should().Be("S24-BLACK");
        second.Items.Single().Id.Should().NotBe(first.Items.Single().Id);
        var all = (await service.GetCodOrdersAsync(query with { Status = null, PageSize = 20 })).Value;
        all.TotalCount.Should().Be(3);
        all.Items.Should().NotContain(order => order.Id == qr.Id);
        var future = (await service.GetCodOrdersAsync(query with { FromDate = DateTimeOffset.UtcNow.AddDays(1) })).Value;
        future.Items.Should().BeEmpty();
    }
}
