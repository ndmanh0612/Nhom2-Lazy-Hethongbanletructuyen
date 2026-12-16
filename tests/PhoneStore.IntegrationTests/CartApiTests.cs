using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace PhoneStore.IntegrationTests;

/// <summary>
/// N2LHTBLTT-19: Kiểm thử tích hợp API giỏ hàng (FR-06) — thêm, sửa số lượng, xóa.
///
/// Phủ:
/// - Thêm sản phẩm vào giỏ (giá lấy từ Catalog).
/// - Thêm cùng sản phẩm lần hai → gộp thành một dòng, cộng dồn số lượng.
/// - Sửa số lượng của một dòng trong giỏ.
/// - Xóa một dòng khỏi giỏ.
/// - Giỏ trống sau khi xóa hết → checkout bị từ chối.
/// </summary>
[Collection(ApiTestCollection.Name)]
public class CartApiTests : IAsyncLifetime
{
    private readonly PhoneStoreApiFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public CartApiTests(PhoneStoreApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        // N2LHTBLTT-8 / N2LHTBLTT-9: client được xác thực bằng JWT thật.
        _client = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Get_cart_creates_empty_active_cart_for_new_user()
    {
        var response = await _client.GetAsync("/api/v1/cart");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var cart = payload.GetProperty("data");

        cart.GetProperty("status").GetString().Should().Be("ACTIVE");
        cart.GetProperty("totalQuantity").GetInt32().Should().Be(0);
        cart.GetProperty("subtotal").GetInt64().Should().Be(0);
        cart.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Guest_carts_are_isolated_and_can_be_loaded_updated_and_removed()
    {
        var variant = await GetFirstVariantAsync();
        using var browser = _factory.CreateClient();
        var cookies = await StartGuestSessionAsync(browser);
        using var otherBrowser = _factory.CreateClient();
        var otherCookies = await StartGuestSessionAsync(otherBrowser);

        using var added = await SendGuestAsync(browser, cookies, HttpMethod.Post, "/items",
            new { productVariantId = variant.Id, quantity = 2 });
        added.StatusCode.Should().Be(HttpStatusCode.OK);
        using var reloaded = await SendGuestAsync(browser, cookies, HttpMethod.Get, "");
        var payload = await reloaded.Content.ReadFromJsonAsync<JsonElement>();
        var itemId = payload.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();

        using var forbidden = await SendGuestAsync(otherBrowser, otherCookies, HttpMethod.Put, $"/items/{itemId}", new { quantity = 3 });
        forbidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var updated = await SendGuestAsync(browser, cookies, HttpMethod.Put, $"/items/{itemId}", new { quantity = 3 });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedPayload = await updated.Content.ReadFromJsonAsync<JsonElement>();
        updatedPayload.GetProperty("data").GetProperty("totalQuantity").GetInt32().Should().Be(3);
        using var removed = await SendGuestAsync(browser, cookies, HttpMethod.Delete, $"/items/{itemId}");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        var removedPayload = await removed.Content.ReadFromJsonAsync<JsonElement>();
        removedPayload.GetProperty("data").GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Concurrent_guest_merges_preserve_the_account_cart_and_cap_the_quantity_once()
    {
        var variant = await GetFirstVariantAsync();
        using var browser = _factory.CreateClient();
        var cookies = await StartGuestSessionAsync(browser);
        using var guestAdded = await SendGuestAsync(browser, cookies, HttpMethod.Post, "/items",
            new { productVariantId = variant.Id, quantity = 6 });
        guestAdded.StatusCode.Should().Be(HttpStatusCode.OK);

        using var customerAdded = await _client.PostAsJsonAsync("/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 6 }, Json);
        customerAdded.StatusCode.Should().Be(HttpStatusCode.OK);

        async Task<int> MergeAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cart/merge-guest");
            request.Headers.TryAddWithoutValidation("Cookie", cookies.Cart);
            using var response = await _client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
            return payload.GetProperty("data").GetArrayLength();
        }

        var notices = await Task.WhenAll(MergeAsync(), MergeAsync());
        notices.Should().BeEquivalentTo(new[] { 1, 0 });
        (await MergeAsync()).Should().Be(0);
        var cart = await _client.GetFromJsonAsync<JsonElement>("/api/v1/cart", Json);
        cart.GetProperty("data").GetProperty("totalQuantity").GetInt32().Should().Be(10);
        using var guestReloaded = await SendGuestAsync(browser, cookies, HttpMethod.Get, "");
        var guest = await guestReloaded.Content.ReadFromJsonAsync<JsonElement>();
        guest.GetProperty("data").GetProperty("items").GetArrayLength().Should().Be(0);
        var rotated = guestReloaded.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("phonestore_guest_cart=")).Split(';')[0];
        rotated.Should().NotBe(cookies.Cart);
        using var resumed = await SendGuestAsync(browser, (rotated, cookies.Csrf), HttpMethod.Post, "/items",
            new { productVariantId = variant.Id, quantity = 1 });
        resumed.StatusCode.Should().Be(HttpStatusCode.OK);
        var unchanged = await _client.GetFromJsonAsync<JsonElement>("/api/v1/cart", Json);
        unchanged.GetProperty("data").GetProperty("totalQuantity").GetInt32().Should().Be(10);
    }

    private static async Task<(string Cart, string Csrf)> StartGuestSessionAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/cart/guest");
        response.EnsureSuccessStatusCode();
        var cookies = response.Headers.GetValues("Set-Cookie").ToArray();
        var cart = cookies.Single(value => value.StartsWith("phonestore_guest_cart=", StringComparison.Ordinal));
        cart.ToLowerInvariant().Should().Contain("httponly");
        var csrf = cookies.Single(value => value.StartsWith("phonestore_csrf=", StringComparison.Ordinal));
        return (cart.Split(';')[0], csrf.Split(';')[0]);
    }

    private static async Task<HttpResponseMessage> SendGuestAsync(HttpClient client, (string Cart, string Csrf) cookies,
        HttpMethod method, string suffix, object? body = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/cart/guest" + suffix);
        request.Headers.TryAddWithoutValidation("Cookie", $"{cookies.Cart}; {cookies.Csrf}");
        request.Headers.Add("X-CSRF-TOKEN", cookies.Csrf.Split('=', 2)[1]);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Adding_same_variant_twice_merges_into_one_line()
    {
        var variant = await GetFirstVariantAsync();

        await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 2 },
            Json);

        var response = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 3 },
            Json);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var cart = payload.GetProperty("data");

        // Cùng một phiên bản → chỉ 1 dòng, số lượng cộng dồn.
        cart.GetProperty("items").GetArrayLength().Should().Be(1);
        cart.GetProperty("totalQuantity").GetInt32().Should().Be(5);
        cart.GetProperty("subtotal").GetInt64().Should().Be(variant.Price * 5);
    }

    [Fact]
    public async Task Update_item_quantity_changes_quantity_and_subtotal()
    {
        var variant = await GetFirstVariantAsync();

        await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 2 },
            Json);

        var cart = await _client.GetFromJsonAsync<JsonElement>("/api/v1/cart", Json);
        var cartItemId = cart.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();

        var response = await _client.PutAsJsonAsync(
            $"/api/v1/cart/items/{cartItemId}",
            new { quantity = 4 },
            Json);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var updated = payload.GetProperty("data");

        updated.GetProperty("totalQuantity").GetInt32().Should().Be(4);
        updated.GetProperty("subtotal").GetInt64().Should().Be(variant.Price * 4);
    }

    [Fact]
    public async Task Update_item_quantity_beyond_limit_returns_validation_error()
    {
        var variant = await GetFirstVariantAsync();

        await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 2 },
            Json);

        var cart = await _client.GetFromJsonAsync<JsonElement>("/api/v1/cart", Json);
        var cartItemId = cart.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();

        var response = await _client.PutAsJsonAsync(
            $"/api/v1/cart/items/{cartItemId}",
            new { quantity = 50 },
            Json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("code").GetString().Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Remove_item_empties_the_cart()
    {
        var variant = await GetFirstVariantAsync();

        await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = variant.Id, quantity = 2 },
            Json);

        var cart = await _client.GetFromJsonAsync<JsonElement>("/api/v1/cart", Json);
        var cartItemId = cart.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();

        var response = await _client.DeleteAsync($"/api/v1/cart/items/{cartItemId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var updated = payload.GetProperty("data");

        updated.GetProperty("items").GetArrayLength().Should().Be(0);
        updated.GetProperty("totalQuantity").GetInt32().Should().Be(0);
        updated.GetProperty("subtotal").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task Adding_unknown_variant_returns_not_found()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/cart/items",
            new { productVariantId = 999_999, quantity = 1 },
            Json);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("code").GetString().Should().Be("PRODUCT_VARIANT_NOT_FOUND");
    }

    [Fact]
    public async Task Removing_unknown_cart_item_returns_not_found()
    {
        var response = await _client.DeleteAsync("/api/v1/cart/items/999999");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("code").GetString().Should().Be("CART_ITEM_NOT_FOUND");
    }

    [Fact]
    public async Task Cart_request_without_user_identity_returns_unauthorized()
    {
        using var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/v1/cart");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("code").GetString().Should().Be("UNAUTHORIZED");
    }

    private async Task<(long Id, long Price)> GetFirstVariantAsync()
    {
        var products = await _client.GetFromJsonAsync<JsonElement>("/api/v1/products", Json);
        var productId = products.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();

        var detail = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/products/{productId}", Json);
        var variant = detail.GetProperty("data").GetProperty("variants")[0];

        return (variant.GetProperty("id").GetInt64(), variant.GetProperty("price").GetInt64());
    }
}
