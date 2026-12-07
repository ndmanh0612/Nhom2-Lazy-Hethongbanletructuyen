namespace PhoneStore.Modules.Identity.Infrastructure.Services;

public sealed class PasswordResetSmtpOptions
{
    public const string SectionName = "Email:Smtp";

    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "PhoneStore";
    public bool EnableSsl { get; set; } = true;

    public bool IsConfigured => Enabled
        && !string.IsNullOrWhiteSpace(Host)
        && Port is > 0 and <= 65535
        && !string.IsNullOrWhiteSpace(Username)
        && !string.IsNullOrWhiteSpace(Password)
        && !string.IsNullOrWhiteSpace(FromAddress);
}
