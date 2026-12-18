using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Application.Services;

public interface IOrderConfirmationEmailSender
{
    bool IsConfigured { get; }

    Task SendAsync(string email, string fullName, OrderEntity order, CancellationToken cancellationToken = default);

    Task SendStatusChangedAsync(
        string email,
        string fullName,
        OrderEntity order,
        string? note = null,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
