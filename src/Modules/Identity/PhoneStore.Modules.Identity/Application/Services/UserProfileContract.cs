using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;

namespace PhoneStore.Modules.Identity.Application.Services;

/// <summary>
/// Triển khai <see cref="IUserProfileContract"/> để cung cấp tên hiển thị đáng tin cậy
/// của người dùng từ schema <c>identity</c> cho các module khác.
/// </summary>
public sealed class UserProfileContract : IUserProfileContract
{
    private readonly IdentityDbContext _dbContext;

    public UserProfileContract(IdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<UserDisplayInfo?> GetUserDisplayInfoAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return null;
        }

        return await _dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new UserDisplayInfo(user.Id, user.FullName, user.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
