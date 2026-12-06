using System.Net;
using Xunit;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PhoneStore.BuildingBlocks.Infrastructure.Identity;
using PhoneStore.BuildingBlocks.Infrastructure.Web;

namespace PhoneStore.UnitTests;

public class SecurityDefaultsTests
{
    [Fact]
    public void New_endpoints_require_authentication_by_default()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuthorization();
        using var provider = services.BuildServiceProvider();
        var policy = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;
        policy.Should().NotBeNull();
        policy!.Requirements.Should().ContainSingle(x => x is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    [Theory]
    [InlineData("172.30.42.10", "172.30.42.0/24", true)]
    [InlineData("198.51.100.1", "172.30.42.0/24", false)]
    [InlineData("127.0.0.1", null, false)]
    public async Task Only_configured_proxy_can_forward_ip_and_scheme_and_host_is_never_forwarded(
        string peer, string? network, bool trusted)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReverseProxy:KnownNetworks:0"] = network
        }.Where(x => x.Value is not null)).Build();
        var services = new ServiceCollection();
        services.AddTrustedProxyHeaders(configuration);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("store.example");
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers["X-Forwarded-Host"] = "attacker.example";
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, options);
        await middleware.Invoke(context);
        context.Request.Scheme.Should().Be(trusted ? "https" : "http");
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse(trusted ? "203.0.113.10" : peer));
        context.Request.Host.Value.Should().Be("store.example");
    }
}
