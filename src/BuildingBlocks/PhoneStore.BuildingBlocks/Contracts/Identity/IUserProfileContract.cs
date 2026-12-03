namespace PhoneStore.BuildingBlocks.Contracts.Identity;

/// <summary>
/// Thông tin hiển thị tối thiểu của người dùng dùng cho các module khác
/// (ví dụ hiển thị tên người đánh giá sản phẩm trong Catalog).
/// Không bao gồm email, mật khẩu hay dữ liệu nhạy cảm.
/// </summary>
public sealed record UserDisplayInfo(
    long UserId,
    string FullName,
    bool IsActive);

/// <summary>
/// Hợp đồng liên module để tra cứu thông tin hiển thị tối thiểu của người dùng từ Identity.
/// </summary>
public interface IUserProfileContract
{
    Task<UserDisplayInfo?> GetUserDisplayInfoAsync(long userId, CancellationToken cancellationToken = default);
}
