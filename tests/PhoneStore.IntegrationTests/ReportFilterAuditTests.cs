using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Inventory.Application.DTOs;
using PhoneStore.Modules.Inventory.Application.Services;
using PhoneStore.Modules.Order.Application.Services;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class ReportFilterAuditTests(PhoneStoreApiFactory factory)
{
    [Fact]
    public async Task Reports_accept_local_offset_and_reject_inverted_ranges()
    {
        using var scope = factory.Services.CreateScope();
        var stock = scope.ServiceProvider.GetRequiredService<IInventoryService>();
        var report = scope.ServiceProvider.GetRequiredService<IReportingService>();
        var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));
        var from = now.AddDays(-1);
        var to = now.AddDays(1);
        await stock.GetMovementsAsync(new(null, null, null, from, to));
        await report.GetRevenueReportAsync(from, to);
        await Assert.ThrowsAsync<ValidationException>(() =>
            stock.GetMovementsAsync(new(null, null, null, to, from)));
        await Assert.ThrowsAsync<ValidationException>(() => report.GetRevenueReportAsync(to, from));
    }
}
