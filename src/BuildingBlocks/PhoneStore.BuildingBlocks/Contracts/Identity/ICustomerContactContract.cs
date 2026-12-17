namespace PhoneStore.BuildingBlocks.Contracts.Identity;

public sealed record CustomerContactDto(long UserId, string Email, string FullName);

public interface ICustomerContactContract
{
    Task<CustomerContactDto?> GetCustomerContactAsync(long userId, CancellationToken cancellationToken = default);
}
