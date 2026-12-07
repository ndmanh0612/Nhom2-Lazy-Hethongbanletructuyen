using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;
using PhoneStore.Modules.Identity.Application.Services;

namespace PhoneStore.Modules.Identity.Infrastructure.Services;

public sealed class SmtpPasswordResetEmailSender(IOptions<PasswordResetSmtpOptions> options)
    : IPasswordResetEmailSender
{
    private readonly PasswordResetSmtpOptions _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public async Task SendAsync(string email, string fullName, string otp, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("SMTP password reset email is not configured.");

        using var message = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName, Encoding.UTF8),
            Subject = "Mã xác nhận đặt lại mật khẩu PhoneStore",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false,
            Body = $"Xin chào {fullName},\n\nMã xác nhận đặt lại mật khẩu PhoneStore của bạn là: {otp}\n\nMã có hiệu lực trong 10 phút và chỉ sử dụng một lần. Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này."
        };
        message.To.Add(new MailAddress(email));

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(_options.Username, _options.Password)
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await client.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("SMTP password reset email timed out.", exception);
        }
    }
}
