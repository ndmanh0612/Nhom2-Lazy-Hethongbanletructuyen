using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class EngagementApiTests : IAsyncLifetime
{
    private readonly PhoneStoreApiFactory _factory;
    private HttpClient _anonymousClient = null!;
    private HttpClient _customerAClient = null!;
    private HttpClient _customerBClient = null!;
    private HttpClient _staffClient = null!;
    private HttpClient _adminClient = null!;
    private long _productId;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EngagementApiTests(PhoneStoreApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _anonymousClient = _factory.CreateClient();
        _customerAClient = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        _customerBClient = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        _staffClient = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        _adminClient = await AuthTestHelper.CreateAuthenticatedAdminAsync(_factory);

        var productsResponse = await _anonymousClient.GetFromJsonAsync<JsonElement>("/api/v1/products", Json);
        _productId = productsResponse.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetInt64();
    }

    public Task DisposeAsync()
    {
        _anonymousClient.Dispose();
        _customerAClient.Dispose();
        _customerBClient.Dispose();
        _staffClient.Dispose();
        _adminClient.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Put_review_ignores_client_reviewer_name_hides_user_id_and_computes_is_mine()
    {
        var upsertResponse = await _customerAClient.PutAsJsonAsync(
            $"/api/v1/products/{_productId}/reviews",
            new { reviewerName = "Admin Giả Mạo", userId = 999999, rating = 5, comment = "Sản phẩm rất tốt" },
            Json);

        upsertResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var upsertPayload = await upsertResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        var review = upsertPayload.GetProperty("data");

        review.GetProperty("reviewerName").GetString().Should().Be("Nguyễn Test");
        review.GetProperty("isMine").GetBoolean().Should().BeTrue();
        review.TryGetProperty("userId", out _).Should().BeFalse();

        // Khách hàng B xem: IsMine phải là false, không có userId.
        var listAsB = await _customerBClient.GetFromJsonAsync<JsonElement>($"/api/v1/products/{_productId}/reviews", Json);
        var itemForB = listAsB.GetProperty("data").GetProperty("items")
            .EnumerateArray()
            .First(i => i.GetProperty("id").GetInt64() == review.GetProperty("id").GetInt64());
        itemForB.GetProperty("isMine").GetBoolean().Should().BeFalse();
        itemForB.TryGetProperty("userId", out _).Should().BeFalse();

        // Khách chưa đăng nhập xem: IsMine phải là false, không có userId.
        var listAsGuest = await _anonymousClient.GetFromJsonAsync<JsonElement>($"/api/v1/products/{_productId}/reviews", Json);
        var itemForGuest = listAsGuest.GetProperty("data").GetProperty("items")
            .EnumerateArray()
            .First(i => i.GetProperty("id").GetInt64() == review.GetProperty("id").GetInt64());
        itemForGuest.GetProperty("isMine").GetBoolean().Should().BeFalse();
        itemForGuest.TryGetProperty("userId", out _).Should().BeFalse();

        // Khách hàng A xóa đánh giá của chính mình.
        var deleteResponse = await _customerAClient.DeleteAsync($"/api/v1/products/{_productId}/reviews");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Customer_only_engagement_endpoints_reject_guest_staff_and_admin()
    {
        // Guest -> 401 Unauthorized
        (await _anonymousClient.PutAsJsonAsync($"/api/v1/products/{_productId}/reviews", new { rating = 5, comment = "x" }, Json))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _anonymousClient.DeleteAsync($"/api/v1/products/{_productId}/reviews"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _anonymousClient.GetAsync("/api/v1/me/wishlist"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _anonymousClient.PutAsync($"/api/v1/me/wishlist/{_productId}", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _anonymousClient.DeleteAsync($"/api/v1/me/wishlist/{_productId}"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Staff -> 403 Forbidden
        (await _staffClient.PutAsJsonAsync($"/api/v1/products/{_productId}/reviews", new { rating = 5, comment = "x" }, Json))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _staffClient.GetAsync("/api/v1/me/wishlist"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _staffClient.PutAsync($"/api/v1/me/wishlist/{_productId}", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin -> 403 Forbidden
        (await _adminClient.PutAsJsonAsync($"/api/v1/products/{_productId}/reviews", new { rating = 5, comment = "x" }, Json))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _adminClient.GetAsync("/api/v1/me/wishlist"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _adminClient.PutAsync($"/api/v1/me/wishlist/{_productId}", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Wishlist_crud_works_for_customer_and_is_isolated_per_user()
    {
        var addRes = await _customerAClient.PutAsync($"/api/v1/me/wishlist/{_productId}", null);
        addRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var listA = await _customerAClient.GetFromJsonAsync<JsonElement>("/api/v1/me/wishlist", Json);
        listA.GetProperty("data").EnumerateArray().Select(x => x.GetInt64()).Should().Contain(_productId);

        var listB = await _customerBClient.GetFromJsonAsync<JsonElement>("/api/v1/me/wishlist", Json);
        listB.GetProperty("data").EnumerateArray().Select(x => x.GetInt64()).Should().NotContain(_productId);

        var removeRes = await _customerAClient.DeleteAsync($"/api/v1/me/wishlist/{_productId}");
        removeRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Per_user_rate_limit_returns_429_for_excessive_requests_without_blocking_other_users()
    {
        using var spammer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        using var otherUser = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);

        HttpResponseMessage? lastResponse = null;
        for (var i = 0; i < 35; i++)
        {
            lastResponse = await spammer.GetAsync("/api/v1/me/wishlist");
            if (lastResponse.StatusCode == HttpStatusCode.TooManyRequests)
            {
                break;
            }
        }

        lastResponse.Should().NotBeNull();
        lastResponse!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        var payload = await lastResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("code").GetString().Should().Be("RATE_LIMIT_EXCEEDED");

        // Người dùng khác không bị ảnh hưởng bởi quota của spammer.
        var otherResponse = await otherUser.GetAsync("/api/v1/me/wishlist");
        otherResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Public_get_reviews_is_not_rate_limited_and_not_cached_with_wrong_is_mine()
    {
        await _customerAClient.PutAsJsonAsync(
            $"/api/v1/products/{_productId}/reviews",
            new { rating = 5, comment = "Review kiểm tra không cache nhầm IsMine" },
            Json);

        // Gửi 40 lần GET công khai không bị 429 (vượt ngưỡng 30 của per-user).
        for (var i = 0; i < 40; i++)
        {
            var res = await _anonymousClient.GetAsync($"/api/v1/products/{_productId}/reviews");
            res.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Customer A xem -> IsMine = true; ngay sau đó Customer B và Guest xem -> IsMine = false.
        var resA = await _customerAClient.GetFromJsonAsync<JsonElement>($"/api/v1/products/{_productId}/reviews", Json);
        resA.GetProperty("data").GetProperty("items").EnumerateArray()
            .Any(x => x.GetProperty("isMine").GetBoolean()).Should().BeTrue();

        var resB = await _customerBClient.GetFromJsonAsync<JsonElement>($"/api/v1/products/{_productId}/reviews", Json);
        resB.GetProperty("data").GetProperty("items").EnumerateArray()
            .Should().AllSatisfy(x => x.GetProperty("isMine").GetBoolean().Should().BeFalse());

        var resGuest = await _anonymousClient.GetFromJsonAsync<JsonElement>($"/api/v1/products/{_productId}/reviews", Json);
        resGuest.GetProperty("data").GetProperty("items").EnumerateArray()
            .Should().AllSatisfy(x => x.GetProperty("isMine").GetBoolean().Should().BeFalse());
    }
}
