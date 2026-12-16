using PhoneStore.BuildingBlocks.Domain;
using PhoneStore.BuildingBlocks.Exceptions;

namespace PhoneStore.Modules.Identity.Domain.Entities;

public class User : AggregateRoot<long>
{
    private const int FailedLoginLimit = 5;
    private static readonly TimeSpan LoginLockoutDuration = TimeSpan.FromMinutes(15);

    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public UserRole Role { get; private set; } = UserRole.CUSTOMER;
    public bool IsActive { get; private set; } = true;
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? LockoutUntil { get; private set; }
    public string? VerifiedPhone { get; private set; }

    private readonly List<Address> _addresses = [];
    public IReadOnlyCollection<Address> Addresses => _addresses.AsReadOnly();

    protected User() { }

    public static User CreateCustomer(string email, string passwordHash, string fullName, string? phone = null)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return new User
        {
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            FullName = fullName.Trim(),
            Phone = NormalizePhone(phone),
            Role = UserRole.CUSTOMER,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public static User CreateStaff(string email, string passwordHash, string fullName, string? phone = null)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return new User
        {
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            FullName = fullName.Trim(),
            Phone = NormalizePhone(phone),
            Role = UserRole.STAFF,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// FR-15: Tạo tài khoản nhân viên với vai trò được chỉ định.
    /// Chỉ ADMIN được gọi method này (kiểm tra ở tầng endpoint).
    /// </summary>
    public static User CreateWithRole(
        string email,
        string passwordHash,
        string fullName,
        UserRole role,
        string? phone = null)
    {
        if (role is not (UserRole.STAFF or UserRole.ADMIN))
        {
            throw new ValidationException(
                "role",
                "Dùng CreateCustomer cho khách hàng; tài khoản nhân viên phải có vai trò STAFF hoặc ADMIN.");
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();
        return new User
        {
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            FullName = fullName.Trim(),
            Phone = NormalizePhone(phone),
            Role = role,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>Chuẩn hoá số điện thoại về dạng 0xxxxxxxxx (bỏ khoảng trắng, đổi +84/84 thành 0); rỗng thành null.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (digits.StartsWith("+84")) digits = "0" + digits[3..];
        else if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        return digits;
    }

    public void UpdateProfile(string fullName, string? phone)
    {
        var normalizedPhone = NormalizePhone(phone);
        if (!string.Equals(Phone, normalizedPhone, StringComparison.Ordinal)) VerifiedPhone = null;
        FullName = fullName.Trim();
        Phone = normalizedPhone;
        Touch();
    }

    public void UpdatePassword(string newPasswordHash)
    {
        PasswordHash = newPasswordHash;
        Touch();
    }

    public bool IsTemporarilyLocked(DateTimeOffset now) => LockoutUntil > now;

    public void RecordFailedLogin(DateTimeOffset now)
    {
        if (IsTemporarilyLocked(now))
        {
            return;
        }

        if (LockoutUntil.HasValue)
        {
            ClearFailedLogins();
        }

        FailedLoginCount++;
        if (FailedLoginCount >= FailedLoginLimit)
        {
            LockoutUntil = now + LoginLockoutDuration;
        }
    }

    public void ClearFailedLogins()
    {
        FailedLoginCount = 0;
        LockoutUntil = null;
    }


    public void VerifyPhone(string normalizedPhone)
    {
        VerifiedPhone = normalizedPhone;
        Touch();
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        Touch();
    }

    /// <summary>
    /// FR-15: Đổi vai trò của tài khoản.
    /// Không cho phép hạ cấp quyền của chính mình (chống khoá mình khỏi hệ thống).
    /// </summary>
    public void ChangeRole(UserRole newRole)
    {
        if (Role == UserRole.CUSTOMER || newRole is not (UserRole.STAFF or UserRole.ADMIN))
        {
            throw new ValidationException(
                "role",
                "Vai trò CUSTOMER dành cho khách hàng. Muốn hạ quyền nhân viên thì dùng API khóa tài khoản.");
        }

        if (Role == newRole)
        {
            return;
        }

        Role = newRole;
        Touch();
    }

    /// <summary>
    /// FR-15: Khóa / mở khóa tài khoản. Không cho phép tự khóa chính mình.
    /// </summary>
    public void Lock(bool isLocked)
    {
        if (isLocked && IsActive is false)
        {
            return;
        }

        SetActive(!isLocked);
    }
}
