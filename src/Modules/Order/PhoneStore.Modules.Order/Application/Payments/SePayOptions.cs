using System.Security.Cryptography;
using System.Text;

namespace PhoneStore.Modules.Order.Application.Payments;

public sealed class SePayOptions
{
    public const string SectionName = "Payments:SePay";
    public bool Enabled { get; set; }
    public string Environment { get; set; } = "sandbox";
    public string MerchantId { get; set; } = "";
    public string MerchantSecretKey { get; set; } = "";
    public string IpnSecretKey { get; set; } = "";
    public string PublicOrigin { get; set; } = "https://phonestore.lazi.id.vn";

    public bool IsValid() => !Enabled ||
        (!string.IsNullOrWhiteSpace(MerchantId) && MerchantSecretKey.Length >= 24 && IpnSecretKey.Length >= 24
            && Uri.TryCreate(PublicOrigin, UriKind.Absolute, out var origin)
            && origin.Scheme == Uri.UriSchemeHttps && Environment is "sandbox" or "production");

    public bool MatchesIpnSecret(string? suppliedKey)
    {
        if (!Enabled || IpnSecretKey.Length < 24 || string.IsNullOrWhiteSpace(suppliedKey))
            return false;

        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(IpnSecretKey));
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedKey.Trim()));
        return CryptographicOperations.FixedTimeEquals(expectedHash, suppliedHash);
    }

    public string CheckoutUrl => Environment == "production"
        ? "https://pay.sepay.vn/v1/checkout/init"
        : "https://pay-sandbox.sepay.vn/v1/checkout/init";
}
