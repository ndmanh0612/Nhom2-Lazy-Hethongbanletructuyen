using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace PhoneStore.BuildingBlocks.Infrastructure.Web;

public static class TrustedProxyRegistration
{
    public static IServiceCollection AddTrustedProxyHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        // Trust only explicitly configured Docker networks; never accept a forwarded host.
        var networks = configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            // ASP.NET treats two empty trust lists as trust-all. This sentinel keeps trust closed
            // when no Docker CIDRs are configured (e.g. direct local development).
            options.KnownProxies.Add(IPAddress.None);
            foreach (var network in networks)
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });
        return services;
    }
}
