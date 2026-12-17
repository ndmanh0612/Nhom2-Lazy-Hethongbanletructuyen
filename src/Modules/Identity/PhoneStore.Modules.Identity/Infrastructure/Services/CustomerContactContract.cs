using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;

namespace PhoneStore.Modules.Identity.Infrastructure.Services;

public sealed class CustomerContactContract(IdentityDbContext dbContext) : ICustomerContactContract
{
    public async Task<CustomerContactDto?> GetCustomerContactAsync(long userId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new CustomerContactDto(u.Id, u.Email, u.FullName))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
