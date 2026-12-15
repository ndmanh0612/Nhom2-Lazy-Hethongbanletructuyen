using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace PhoneStore.Modules.Cart.Endpoints;

internal sealed class GuestCartCookie(HttpContext context, IDataProtectionProvider protection)
{
    private const string Name = "phonestore_guest_cart";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("PhoneStore.Cart.GuestCart.v1").ToTimeLimitedDataProtector();

    public string? Read()
    {
        var value = context.Request.Cookies[Name];
        if (string.IsNullOrEmpty(value))
            return null;

        try
        {
            return Hash(_protector.Unprotect(value));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public string Create()
    {
        var identifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var options = CookieOptions();
        options.MaxAge = Lifetime;
        context.Response.Cookies.Append(Name, _protector.Protect(identifier, Lifetime), options);
        return Hash(identifier);
    }

    public void Delete() => context.Response.Cookies.Delete(Name, CookieOptions());

    private CookieOptions CookieOptions() => new()
    {
        HttpOnly = true,
        Secure = context.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/cart"
    };

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
