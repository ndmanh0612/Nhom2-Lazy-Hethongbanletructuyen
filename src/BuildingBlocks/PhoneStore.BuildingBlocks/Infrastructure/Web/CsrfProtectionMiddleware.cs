using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PhoneStore.BuildingBlocks.Common;

namespace PhoneStore.BuildingBlocks.Infrastructure.Web;

/// <summary>
/// N2LHTBLTT-38: Bảo vệ CSRF cho các request thay đổi trạng thái (POST/PUT/PATCH/DELETE).
///
/// Cơ chế: server cấp một CSRF token ngẫu nhiên lưu trong cookie
/// <see cref="AuthCookies.CsrfToken"/> (đọc được bởi JavaScript) và gắn vào
/// header <see cref="AuthHeaders.CsrfToken"/> khi client gọi API. Với các
/// request không an toàn, middleware kiểm tra header có khớp cookie hay không.
///
/// Vì API dùng Bearer token trong header (không phải cookie tự động gửi),
/// CSRF về mặt kỹ thuật không áp dụng cho các endpoint đó. Tuy nhiên endpoint
/// nào dùng cookie để xác thực (ví dụ /api/v1/auth/refresh) thì bắt buộc phải
/// qua lớp bảo vệ này.
/// </summary>
public class CsrfProtectionMiddleware
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS", "TRACE" };

    private readonly RequestDelegate _next;
    private readonly ILogger<CsrfProtectionMiddleware> _logger;
    private readonly string[] _allowedOrigins;

    public CsrfProtectionMiddleware(RequestDelegate next, ILogger<CsrfProtectionMiddleware> logger, IConfiguration configuration)
    {
        _next = next;
        _logger = logger;
        _allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (SafeMethods.Contains(context.Request.Method))
        {
            await _next(context);
            return;
        }

        // Cả login/register cũng thay cookie; kiểm tra Origin để chống login CSRF.
        var origin = context.Request.Headers.Origin.ToString();
        var sameOrigin = $"{context.Request.Scheme}://{context.Request.Host}";
        if (context.Request.Path.StartsWithSegments("/api/v1/auth", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(origin)
            && !string.Equals(origin, sameOrigin, StringComparison.OrdinalIgnoreCase)
            && !_allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            await WriteCsrfErrorAsync(context, "Origin không được phép.");
            return;
        }

        // Chỉ các endpoint dùng cookie để xác thực mới cần CSRF token.
        // Endpoint này không nằm trong danh sách dưới thì bỏ qua kiểm tra.
        if (!RequiresCsrfToken(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var cookieToken = context.Request.Cookies[AuthCookies.CsrfToken];
        var headerToken = context.Request.Headers[AuthHeaders.CsrfToken].ToString();

        if (string.IsNullOrWhiteSpace(cookieToken) || string.IsNullOrWhiteSpace(headerToken))
        {
            await WriteCsrfErrorAsync(context, "Thiếu CSRF token trong request.");
            return;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(cookieToken),
                Encoding.UTF8.GetBytes(headerToken)))
        {
            _logger.LogWarning("CSRF token không khớp cho path {Path}", context.Request.Path);
            await WriteCsrfErrorAsync(context, "CSRF token không hợp lệ.");
            return;
        }

        await _next(context);
    }

    /// <summary>
    /// Các endpoint dùng cookie để xác thực nên bắt buộc có CSRF token.
    /// </summary>
    private static bool RequiresCsrfToken(PathString path)
    {
        return path.StartsWithSegments("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/v1/cart/guest/items", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WriteCsrfErrorAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json; charset=utf-8";

        var response = new ErrorResponse
        {
            Code = "CSRF_TOKEN_INVALID",
            Message = message,
            RequestId = context.TraceIdentifier,
            Timestamp = DateTimeOffset.UtcNow
        };

        await context.Response.WriteAsJsonAsync(response);
    }
}

/// <summary>
/// N2LHTBLTT-38: Cấp CSRF token cho client.
/// </summary>
public static class CsrfTokenProvider
{
    /// <summary>
    /// Lấy CSRF token hiện có trong cookie, nếu chưa có thì sinh mới và set cookie.
    ///
    /// N2LHTBLTT-38: cookie luôn được ghi lại trong response, kể cả khi token đã
    /// tồn tại từ request trước. Nhờ vậy client luôn đọc được token hiện hành
    /// từ header Set-Cookie của bất kỳ response nào (đăng nhập, đăng ký, /csrf)
    /// thay vì phải tự nhớ lại giá trị cũ.
    /// </summary>
    public static string GetOrCreate(HttpContext httpContext)
    {
        var existing = httpContext.Request.Cookies[AuthCookies.CsrfToken];
        // Dung hex (chu 0-9, A-F) thay vi Base64 de gia tri cookie khong bi
        // URL-encode khi truyen qua header, tranh lech gia tri giữa request
        // (server tu decode) va header (client gui nguyen ban).
        var token = string.IsNullOrWhiteSpace(existing)
            ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
            : existing;

        httpContext.Response.Cookies.Append(AuthCookies.CsrfToken, token, new CookieOptions
        {
            HttpOnly = false,
            Secure = httpContext.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = DateTimeOffset.UtcNow.AddHours(8)
        });

        return token;
    }
}
