using Microsoft.Extensions.DependencyInjection;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class PrivateCacheAuditTests(PhoneStoreApiFactory factory)
{
    [Theory]
    [InlineData("/api/v1/cart")]
    [InlineData("/api/v1/orders")]
    [InlineData("/api/v1/admin/reports/order-status")]
    public async Task Personal_endpoints_cannot_be_cached_even_on_authentication_failure(string url)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(url);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
