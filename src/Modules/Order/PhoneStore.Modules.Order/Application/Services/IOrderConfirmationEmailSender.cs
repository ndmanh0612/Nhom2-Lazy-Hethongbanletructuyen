using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Application.Services;

public interface IOrderConfirmationEmailSender
{
    bool IsConfigured { get; }

    Task SendAsync(string email, string fullName, OrderEntity order, CancellationToken cancellationToken = default);
}
