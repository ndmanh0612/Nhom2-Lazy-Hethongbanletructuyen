using PhoneStore.BuildingBlocks.Domain;

namespace PhoneStore.Modules.Identity.Domain.Entities;

/// <summary>
/// Mã OTP đặt lại mật khẩu (chỉ lưu SHA-256 hash, hết hạn sau 10 phút).
/// </summary>
public class PasswordResetToken : BaseEntity<long>
{
    public long UserId { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public int FailedAttempts { get; private set; }

    protected PasswordResetToken() { }

    public static PasswordResetToken Create(long userId, string codeHash, DateTimeOffset expiresAt)
    {
        if (userId <= 0)
            throw new ArgumentException("Id người dùng không hợp lệ.", nameof(userId));

        if (string.IsNullOrWhiteSpace(codeHash))
            throw new ArgumentException("Hash mã xác nhận không được để trống.", nameof(codeHash));

        var now = DateTimeOffset.UtcNow;
        return new PasswordResetToken
        {
            UserId = userId,
            CodeHash = codeHash,
            ExpiresAt = expiresAt,
            FailedAttempts = 0,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now && FailedAttempts < 5;

    public void MarkUsed(DateTimeOffset now)
    {
        UsedAt = now;
        UpdatedAt = now;
    }

    public void RegisterFailure(DateTimeOffset now)
    {
        FailedAttempts++;
        UpdatedAt = now;
    }
}
