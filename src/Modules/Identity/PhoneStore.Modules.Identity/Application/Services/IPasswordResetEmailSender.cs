namespace PhoneStore.Modules.Identity.Application.Services;

public interface IPasswordResetEmailSender
{
    bool IsConfigured { get; }

    Task SendAsync(string email, string fullName, string otp, CancellationToken cancellationToken);
}
