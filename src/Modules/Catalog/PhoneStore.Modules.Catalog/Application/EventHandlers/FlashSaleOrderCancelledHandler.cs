using MediatR;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Contracts.Order;

namespace PhoneStore.Modules.Catalog.Application.EventHandlers;

/// <summary>Đơn bị huỷ / giao thất bại thì hoàn lại suất flash sale đã giữ.</summary>
public class FlashSaleOrderCancelledHandler : INotificationHandler<OrderCancelled>
{
    private readonly IFlashSaleContract _flashSaleContract;

    public FlashSaleOrderCancelledHandler(IFlashSaleContract flashSaleContract)
        => _flashSaleContract = flashSaleContract;

    public Task Handle(OrderCancelled notification, CancellationToken cancellationToken)
        => _flashSaleContract.ReleaseByOrderAsync(notification.OrderId, cancellationToken);
}
