using System.Text;
using FluentValidation;
using PhoneStore.BuildingBlocks.Validation;
using PhoneStore.Modules.Identity.Application.DTOs;

namespace PhoneStore.Modules.Identity.Application.Validators;

/// <summary>Quy tắc dữ liệu chuẩn Việt Nam dùng chung.</summary>
internal static class VietnamRules
{
    /// <summary>Di động VN: 0/+84/84 + đầu số 3,5,7,8,9 + 8 chữ số (vd 0912345678, +84912345678).</summary>
    public const string MobilePhone = @"^(0|\+84|84)(3|5|7|8|9)\d{8}$";

    /// <summary>Họ tên: chữ cái Unicode (có dấu tiếng Việt), khoảng trắng, dấu chấm, nháy đơn, gạch nối.</summary>
    public const string PersonName = @"^\p{L}[\p{L}\s.'’-]*$";
}

/// <summary>
/// FR-01 / FR-02: Validation cho đăng ký, đăng nhập và quản lý hồ sơ.
/// </summary>
public class RegisterRequestValidator : AppValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(254)
            .WithMessage("Email không hợp lệ.");

        RuleFor(request => request.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được vượt quá 72 byte UTF-8.")
            .Matches(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)\S+$")
            .WithMessage("Mật khẩu phải có ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và không chứa khoảng trắng.");

        RuleFor(request => request.FullName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(100)
            .Matches(VietnamRules.PersonName)
            .WithMessage("Họ tên chỉ gồm chữ cái (có thể có dấu), tối thiểu 2 và tối đa 100 ký tự.");

        RuleFor(request => request.Phone)
            .Matches(VietnamRules.MobilePhone)
            .When(request => !string.IsNullOrWhiteSpace(request.Phone))
            .WithMessage("Số điện thoại không hợp lệ. Ví dụ hợp lệ: 0912345678.");
    }
}

public class LoginRequestValidator : AppValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(254)
            .WithMessage("Email không hợp lệ.");

        RuleFor(request => request.Password)
            .NotEmpty()
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được để trống và tối đa 72 byte UTF-8.");
    }
}

public class UpdateProfileRequestValidator : AppValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(request => request.FullName)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage("Họ tên không được để trống và tối đa 100 ký tự.");

        RuleFor(request => request.Phone)
            .Matches(VietnamRules.MobilePhone)
            .When(request => !string.IsNullOrWhiteSpace(request.Phone))
            .WithMessage("Số điện thoại không hợp lệ. Ví dụ hợp lệ: 0912345678.");
    }
}

public class ChangePasswordRequestValidator : AppValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(request => request.CurrentPassword)
            .NotEmpty()
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu hiện tại không được để trống và tối đa 72 byte UTF-8.");

        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được vượt quá 72 byte UTF-8.")
            .Matches(@"^(?=.*[A-Za-z])(?=.*\d).+$")
            .WithMessage("Mật khẩu mới phải có ít nhất 8 ký tự, gồm chữ và số.");

        RuleFor(request => request.NewPassword)
            .NotEqual(request => request.CurrentPassword)
            .WithMessage("Mật khẩu mới không được trùng mật khẩu hiện tại.");
    }
}

public class CreateAddressRequestValidator : AppValidator<CreateAddressRequest>
{
    public CreateAddressRequestValidator()
    {
        RuleFor(request => request.ReceiverName)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage("Tên người nhận không được để trống và tối đa 100 ký tự.");

        RuleFor(request => request.ReceiverPhone)
            .NotEmpty()
            .Matches(VietnamRules.MobilePhone)
            .WithMessage("Số điện thoại không hợp lệ.");

        RuleFor(request => request.AddressText)
            .NotEmpty()
            .MaximumLength(500)
            .WithMessage("Địa chỉ không được để trống và tối đa 500 ký tự.");
    }
}

// ---------------------------------------------------------------------------
// FR-15 (N2LHTBLTT-16): Validation cho quản trị tài khoản nhân viên.
// ---------------------------------------------------------------------------

public class CreateStaffRequestValidator : AppValidator<CreateStaffRequest>
{
    public CreateStaffRequestValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(254)
            .WithMessage("Email không hợp lệ.");

        RuleFor(request => request.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được vượt quá 72 byte UTF-8.")
            .Matches(@"^(?=.*[A-Za-z])(?=.*\d).+$")
            .WithMessage("Mật khẩu phải có ít nhất 8 ký tự, gồm chữ và số.");

        RuleFor(request => request.FullName)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage("Họ tên không được để trống và tối đa 100 ký tự.");

        RuleFor(request => request.Role)
            .NotEmpty()
            .Must(role => string.Equals(role, "STAFF", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "ADMIN", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Vai trò chỉ nhận STAFF hoặc ADMIN.");

        RuleFor(request => request.Phone)
            .Matches(VietnamRules.MobilePhone)
            .When(request => !string.IsNullOrWhiteSpace(request.Phone))
            .WithMessage("Số điện thoại không hợp lệ.");
    }
}

public class ChangeRoleRequestValidator : AppValidator<ChangeRoleRequest>
{
    public ChangeRoleRequestValidator()
    {
        RuleFor(request => request.Role)
            .NotEmpty()
            .Must(role => string.Equals(role, "STAFF", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "ADMIN", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Vai trò chỉ nhận STAFF hoặc ADMIN.");
    }
}

public class ResetPasswordRequestValidator : AppValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được vượt quá 72 byte UTF-8.")
            .Matches(@"^(?=.*[A-Za-z])(?=.*\d).+$")
            .WithMessage("Mật khẩu phải có ít nhất 8 ký tự, gồm chữ và số.");
    }
}

public class StaffFilterQueryValidator : AppValidator<StaffFilterQuery>
{
    public StaffFilterQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Số trang phải bắt đầu từ 1.");

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("Số bản ghi mỗi trang phải từ 1 đến 100.");

        RuleFor(query => query.Page)
            .Must((query, page) => ((long)page - 1) * query.PageSize <= int.MaxValue)
            .WithMessage("Số trang vượt quá giới hạn cho phép.");

        RuleFor(query => query.Search).MaximumLength(254);

        RuleFor(query => query.Role)
            .Must(role => string.IsNullOrWhiteSpace(role)
                || role.Equals("STAFF", StringComparison.OrdinalIgnoreCase)
                || role.Equals("ADMIN", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Vai trò chỉ nhận STAFF hoặc ADMIN.");
    }
}

public class ForgotPasswordRequestValidator : AppValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(254)
            .WithMessage("Email không hợp lệ.");
    }
}

public class ResetPasswordWithOtpRequestValidator : AppValidator<ResetPasswordWithOtpRequest>
{
    public ResetPasswordWithOtpRequestValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(254)
            .WithMessage("Email không hợp lệ.");

        RuleFor(request => request.Code)
            .NotEmpty()
            .Matches(@"^\d{6}$")
            .WithMessage("Mã xác nhận phải gồm đúng 6 chữ số.");

        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(72)
            .Must(value => value is null || Encoding.UTF8.GetByteCount(value) <= 72)
            .WithMessage("Mật khẩu không được vượt quá 72 byte UTF-8.")
            .Matches(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)\S+$")
            .WithMessage("Mật khẩu mới phải có ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và không chứa khoảng trắng.");
    }
}

public class UpdateAddressRequestValidator : AppValidator<UpdateAddressRequest>
{
    public UpdateAddressRequestValidator()
    {
        RuleFor(request => request.ReceiverName).NotEmpty().MaximumLength(100);
        RuleFor(request => request.ReceiverPhone).NotEmpty().Matches(VietnamRules.MobilePhone);
        RuleFor(request => request.AddressText).NotEmpty().MaximumLength(500);
    }
}

public class LockAccountRequestValidator : AppValidator<LockAccountRequest>
{
    public LockAccountRequestValidator()
    {
        RuleFor(request => request.Reason).MaximumLength(500);
    }
}
