using System.Net;
using System.Net.Mail;
using System.Text;

namespace PhoneStore.BuildingBlocks.Infrastructure.Email;

public static class SmtpEmailClient
{
    public static async Task SendAsync(
        SmtpEmailOptions options,
        string toEmail,
        string subject,
        string body,
        bool isBodyHtml,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
            throw new InvalidOperationException("SMTP email is not configured.");

        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress, options.FromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = isBodyHtml,
            Body = body
        };
        message.To.Add(new MailAddress(toEmail));

        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(options.Username, options.Password)
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await client.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("SMTP email timed out.", exception);
        }
    }
}
