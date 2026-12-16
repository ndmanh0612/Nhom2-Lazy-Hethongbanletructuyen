using Xunit;
using PhoneStore.Modules.Identity.Application.DTOs;
using PhoneStore.Modules.Identity.Application.Validators;

namespace PhoneStore.UnitTests;

public class PhoneVerificationValidationTests
{
    [Theory]
    [InlineData("")]
    [InlineData("ấấấấấấấấấấấấấấấấấấấấấấấấấ")]
    public void Password_errors_use_the_submitted_field_name(string password)
    {
        var result = new VerifyPhoneRequestValidator().Validate(new VerifyPhoneRequest(password));
        Assert.False(result.IsValid);
        Assert.All(result.Errors, error => Assert.Equal("CurrentPassword", error.PropertyName));
    }
}
