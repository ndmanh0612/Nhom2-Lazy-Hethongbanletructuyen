using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Identity.Application.DTOs;
using PhoneStore.Modules.Identity.Application.Services;
using PhoneStore.Modules.Identity.Domain.Entities;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;

namespace PhoneStore.IntegrationTests;

// Isolate tests that assert the exact number of active administrators from the shared fixture.
public class IdentityHardeningApiTests(PhoneStoreApiFactory factory) : IClassFixture<PhoneStoreApiFactory>
{
    private const string Me = "/api/v1/me";
    private const string Staff = "/api/v1/admin/staff";
    private const string Login = "/api/v1/auth/login";

    [Fact]
    public async Task Admin_reset_is_forbidden_and_concurrent_admin_changes_leave_one_active_admin()
    {
        var email = AuthTestHelper.NewEmail();
        using var seed = await AuthTestHelper.CreateAuthenticatedAdminAsync(factory);
        var seedId = await ReadIdAsync(seed);
        using var creation = await seed.PostAsJsonAsync(Staff,
            new { email, password = "Other@123", fullName = "Other Admin", role = "ADMIN" });
        creation.StatusCode.Should().Be(HttpStatusCode.Created);

        using var other = await AuthTestHelper.CreateAuthenticatedAdminAsync(factory, email, "Other@123");
        var otherId = await ReadIdAsync(other);
        using var reset = await seed.PostAsJsonAsync($"{Staff}/{otherId}/reset-password", new { newPassword = "Denied@123" });
        reset.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var anonymous = factory.CreateClient();
        using var originalPassword = await anonymous.PostAsJsonAsync(Login, new { email, password = "Other@123" });
        originalPassword.StatusCode.Should().Be(HttpStatusCode.OK);

        using var demoteScope = factory.Services.CreateScope();
        using var lockScope = factory.Services.CreateScope();
        var demote = demoteScope.ServiceProvider.GetRequiredService<IIdentityService>();
        var lockAccount = lockScope.ServiceProvider.GetRequiredService<IIdentityService>();
        var results = await Task.WhenAll(
            TryAdminChangeAsync(() => demote.ChangeRoleAsync(otherId, new ChangeRoleRequest("STAFF"), seedId)),
            TryAdminChangeAsync(() => lockAccount.LockAccountAsync(seedId, new LockAccountRequest(true, "Test"), otherId)));
        results.Should().BeEquivalentTo(new[] { "OK", "LAST_ADMIN" });

        var db = demoteScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var lastAdminId = await db.Users
            .Where(user => user.IsActive && user.Role == UserRole.ADMIN).Select(user => user.Id).SingleAsync();
        var remainingAdmin = lastAdminId == seedId ? seed : other;
        using var change = await remainingAdmin.PatchAsJsonAsync($"{Staff}/{lastAdminId}/role", new { role = "STAFF" });
        using var locked = await remainingAdmin.PatchAsJsonAsync($"{Staff}/{lastAdminId}/lock", new { isLocked = true });
        await AssertErrorAsync(change, HttpStatusCode.Conflict, "LAST_ADMIN");
        await AssertErrorAsync(locked, HttpStatusCode.Conflict, "LAST_ADMIN");
    }

    [Fact]
    public async Task Fifth_failed_login_locks_account_revokes_cached_session_and_resets_after_expiry()
    {
        var email = AuthTestHelper.NewEmail();
        using var oldSession = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory, email);
        using var login = factory.CreateClient();
        (await oldSession.GetAsync(Me)).StatusCode.Should().Be(HttpStatusCode.OK);

        var failures = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => login.PostAsJsonAsync(Login, new { email, password = "Wrong@123" })));
        failures.Count(response => response.StatusCode == HttpStatusCode.Unauthorized).Should().Be(4);
        await AssertErrorAsync(failures.Single(response => response.StatusCode == HttpStatusCode.Forbidden),
            HttpStatusCode.Forbidden, "ACCOUNT_TEMPORARILY_LOCKED");
        foreach (var response in failures)
        {
            response.Dispose();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = db.Users.Where(user => user.Email == email);
        var lockoutUntil = await user.Select(user => user.LockoutUntil).SingleAsync();
        lockoutUntil.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(15), TimeSpan.FromSeconds(30));

        using var blocked = await login.PostAsJsonAsync(Login, new { email, password = "Pass@123" });
        await AssertErrorAsync(blocked, HttpStatusCode.Forbidden, "ACCOUNT_TEMPORARILY_LOCKED");
        (await user.Select(user => user.LockoutUntil).SingleAsync()).Should().Be(lockoutUntil);
        (await oldSession.GetAsync(Me)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await oldSession.PostAsJsonAsync("/api/v1/auth/refresh", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await user.ExecuteUpdateAsync(update => update.SetProperty(u => u.LockoutUntil, DateTimeOffset.UtcNow.AddSeconds(-1)));
        (await login.PostAsJsonAsync(Login, new { email, password = "Wrong@123" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await user.Select(u => u.FailedLoginCount).SingleAsync()).Should().Be(1);
        (await login.PostAsJsonAsync(Login, new { email, password = "Pass@123" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.Select(u => u.FailedLoginCount).SingleAsync()).Should().Be(0);
        (await user.Select(u => u.LockoutUntil).SingleAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Production_issues_secure_cookies_and_fifteen_minute_access_token()
    {
        // Khởi động host Development trước để seeder tạo tài khoản mẫu: seeder bỏ qua nếu bảng users đã có dữ liệu,
        // nên nếu test này chạy đầu tiên thì user đăng ký bên dưới sẽ làm các test khác mất admin mẫu.
        factory.CreateClient().Dispose();
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        const string signingKeyVariable = "Authentication__SigningKey";
        var previousSigningKey = Environment.GetEnvironmentVariable(signingKeyVariable);
        // DefaultCredentialGuard khoá tài khoản mẫu khi chạy Production; giữ admin mẫu cho các test khác dùng chung DB.
        const string demoAccountsVariable = "Security__AllowDemoAccounts";
        var previousDemoAccounts = Environment.GetEnvironmentVariable(demoAccountsVariable);
        HttpClient productionClient;
        try
        {
            // The host reads the signing key before WebApplicationFactory applies app configuration callbacks.
            Environment.SetEnvironmentVariable(signingKeyVariable, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            Environment.SetEnvironmentVariable(demoAccountsVariable, "true");
            productionClient = production.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        }
        finally
        {
            Environment.SetEnvironmentVariable(signingKeyVariable, previousSigningKey);
            Environment.SetEnvironmentVariable(demoAccountsVariable, previousDemoAccounts);
        }

        using var client = productionClient;
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = AuthTestHelper.NewEmail(), fullName = "Production Cookies", password = "Pass@123" });
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var cookies = response.Headers.GetValues("Set-Cookie");
        foreach (var cookieName in new[] { AuthCookies.RefreshToken, AuthCookies.CsrfToken })
        {
            cookies.Single(cookie => cookie.StartsWith(cookieName + "=")).Split(';')
                .Select(attribute => attribute.Trim().ToLowerInvariant()).Should().Contain("secure");
        }

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body.GetProperty("data").GetProperty("accessToken").GetString()!);
        (jwt.ValidTo - jwt.ValidFrom).Should().Be(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task Login_limits_anonymous_requests_by_ip_and_profile_limits_by_authenticated_user()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:LoginPermitLimit"] = "2",
                ["RateLimiting:UserPermitLimit"] = "2"
            })));
        using var first = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var second = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var firstToken = first.DefaultRequestHeaders.Authorization!.ToString();
        var secondToken = second.DefaultRequestHeaders.Authorization!.ToString();
        var ip = IPAddress.Parse("192.0.2.10");
        var otherIp = IPAddress.Parse("192.0.2.11");
        var unknownEmail = AuthTestHelper.NewEmail();

        Task<HttpContext> LoginFrom(IPAddress address, string? forwardedFor = null) => limited.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = address;
            if (forwardedFor is not null)
            {
                context.Request.Headers["X-Forwarded-For"] = forwardedFor;
            }

            context.Request.Method = HttpMethods.Post;
            context.Request.Path = Login;
            context.Request.ContentType = "application/json";
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new { email = unknownEmail, password = "Wrong@123" })));
            context.Request.ContentLength = context.Request.Body.Length;
        });

        Task<HttpContext> ProfileFrom(IPAddress address, string token) => limited.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = address;
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = Me;
            context.Request.Headers.Authorization = token;
        });

        (await LoginFrom(ip)).Response.StatusCode.Should().Be(401);
        (await LoginFrom(ip)).Response.StatusCode.Should().Be(401);
        var rejected = await LoginFrom(ip, forwardedFor: otherIp.ToString());
        rejected.Response.StatusCode.Should().Be(429);
        rejected.Response.Headers.RetryAfter.ToString().Should().NotBeNullOrWhiteSpace();
        (await LoginFrom(otherIp)).Response.StatusCode.Should().Be(401);

        (await ProfileFrom(ip, firstToken)).Response.StatusCode.Should().Be(200);
        (await ProfileFrom(ip, firstToken)).Response.StatusCode.Should().Be(200);
        (await ProfileFrom(otherIp, firstToken)).Response.StatusCode.Should().Be(429);
        (await ProfileFrom(ip, secondToken)).Response.StatusCode.Should().Be(200);
    }

    private static async Task<string> TryAdminChangeAsync(Func<Task> change)
    {
        try
        {
            await change();
            return "OK";
        }
        catch (ConflictException exception) when (exception.Code == "LAST_ADMIN")
        {
            return "LAST_ADMIN";
        }
    }

    private static async Task<long> ReadIdAsync(HttpClient client)
    {
        var body = await client.GetFromJsonAsync<JsonElement>(Me);
        return body.GetProperty("data").GetProperty("id").GetInt64();
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode statusCode, string code)
    {
        response.StatusCode.Should().Be(statusCode);
        var problem = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        problem!.Code.Should().Be(code);
    }
}
