using Xunit;
using PhoneStore.Modules.Identity.Application.DTOs;
using PhoneStore.Modules.Identity.Application.Validators;

namespace PhoneStore.UnitTests;

public class LegacyIdentityValidationTests
{
    [Theory]
    [InlineData(23, true)]
    [InlineData(24, false)]
    public void Legacy_otp_reset_enforces_bcrypt_utf8_limit(int chars, bool valid)
    {
        var password = "Aa1" + new string('ấ', chars);
        var result = new ResetPasswordWithOtpRequestValidator()
            .Validate(new ResetPasswordWithOtpRequest("test@example.com", "123456", password));
        Assert.Equal(valid, result.IsValid);
    }

    [Theory]
    [InlineData("0912345678", true)]
    [InlineData("+84912345678", true)]
    [InlineData("84912345678", true)]
    [InlineData("0123456789", false)]
    [InlineData("091234567890", false)]
    public void Address_create_and_update_accept_the_same_phone_numbers(string phone, bool valid)
    {
        Assert.Equal(valid, new CreateAddressRequestValidator()
            .Validate(new CreateAddressRequest("Name", phone, "Address")).IsValid);
        Assert.Equal(valid, new UpdateAddressRequestValidator()
            .Validate(new UpdateAddressRequest("Name", phone, "Address")).IsValid);
    }
}
