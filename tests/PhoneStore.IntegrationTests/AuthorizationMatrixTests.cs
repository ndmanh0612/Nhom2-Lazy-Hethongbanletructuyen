using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace PhoneStore.IntegrationTests;

/// <summary>
/// Ma trận phân quyền cho giỏ hàng và đơn hàng.
///
/// Khẳng định:
/// - Khách B không xem / hủy được đơn của khách A (trả 404, không lộ đơn tồn tại).
/// - Nhân viên / quản trị không dùng được giỏ hàng, không tự checkout, không hủy đơn
///   thay khách (RequireCustomer) nhưng vẫn xem được chi tiết đơn để xử lý.
/// - Khách không gọi được các thao tác của nhân viên.
/// - Người chưa đăng nhập bị chặn 401.
/// - Lịch sử trạng thái lưu đúng người thao tác (ChangedBy).
/// </summary>
[Collection(ApiTestCollection.Name)]
public class AuthorizationMatrixTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PhoneStoreApiFactory _factory;
    private HttpClient _customerA = null!;
    private HttpClient _customerB = null!;
    private HttpClient _staff = null!;

    public AuthorizationMatrixTests(PhoneStoreApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _customerA = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        _customerB = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        _staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
    }

    public Task DisposeAsync()
    {
        _customerA.Dispose();
        _customerB.Dispose();
        _staff.Dispose();
        return Task.CompletedTask;
    }

    // ---------------------------------------------------------------------
    // Khách B với tài nguyên của khách A
    // ---------------------------------------------------------------------

    [Fact]
    public async Task Customer_B_gets_404_when_viewing_order_of_customer_A()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var (status, body) = await ApiTestHelper.SendAsync(_customerB, HttpMethod.Get, $"/api/v1/orders/{orderId}");

        status.Should().Be(HttpStatusCode.NotFound);
        ApiTestHelper.AssertErrorEnvelope(body, "ORDER_NOT_FOUND");
    }

    [Fact]
    public async Task Order_of_another_customer_and_missing_order_look_the_same()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var (otherStatus, otherBody) = await ApiTestHelper.SendAsync(
            _customerB, HttpMethod.Get, $"/api/v1/orders/{orderId}");
        var (missingStatus, missingBody) = await ApiTestHelper.SendAsync(
            _customerB, HttpMethod.Get, $"/api/v1/orders/{long.MaxValue}");

        otherStatus.Should().Be(missingStatus);
        otherBody.GetProperty("code").GetString().Should().Be(missingBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Customer_B_cannot_cancel_order_of_customer_A_and_order_stays_pending()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var (status, body) = await ApiTestHelper.SendAsync(
            _customerB, HttpMethod.Post, $"/api/v1/orders/{orderId}/cancel", new { reason = "Cố hủy đơn của người khác." });

        status.Should().Be(HttpStatusCode.NotFound);
        ApiTestHelper.AssertErrorEnvelope(body, "ORDER_NOT_FOUND");

        var detail = await ApiTestHelper.GetDataAsync(_customerA, $"/api/v1/orders/{orderId}");
        detail.GetProperty("status").GetString().Should().Be("PENDING");
    }

    [Fact]
    public async Task Customer_B_order_list_does_not_contain_orders_of_customer_A()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var list = await ApiTestHelper.GetDataAsync(_customerB, "/api/v1/orders");

        list.GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt64() == orderId);
    }

    // ---------------------------------------------------------------------
    // Nhân viên / quản trị: không dùng chức năng mua hàng của khách
    // ---------------------------------------------------------------------

    [Fact]
    public async Task Staff_cannot_use_cart()
    {
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(_staff);

        var (getStatus, _) = await ApiTestHelper.SendAsync(_staff, HttpMethod.Get, "/api/v1/cart");
        var (addStatus, _) = await ApiTestHelper.SendAsync(
            _staff, HttpMethod.Post, "/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 });

        getStatus.Should().Be(HttpStatusCode.Forbidden);
        addStatus.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_cannot_checkout()
    {
        var (status, body) = await ApiTestHelper.SendAsync(_staff, HttpMethod.Post, "/api/v1/orders/checkout", ValidCheckoutBody);

        status.Should().Be(HttpStatusCode.Forbidden);
        ApiTestHelper.AssertErrorEnvelope(body, "FORBIDDEN");
    }

    [Fact]
    public async Task Admin_cannot_checkout()
    {
        using var admin = await AuthTestHelper.CreateAuthenticatedAdminAsync(_factory);

        var (status, _) = await ApiTestHelper.SendAsync(admin, HttpMethod.Post, "/api/v1/orders/checkout", ValidCheckoutBody);

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_cannot_list_orders_as_a_customer()
    {
        var (status, _) = await ApiTestHelper.SendAsync(_staff, HttpMethod.Get, "/api/v1/orders");

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_cannot_cancel_order_on_behalf_of_customer()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var (status, _) = await ApiTestHelper.SendAsync(
            _staff, HttpMethod.Post, $"/api/v1/orders/{orderId}/cancel", new { reason = "Nhân viên tự hủy." });

        status.Should().Be(HttpStatusCode.Forbidden);

        var detail = await ApiTestHelper.GetDataAsync(_customerA, $"/api/v1/orders/{orderId}");
        detail.GetProperty("status").GetString().Should().Be("PENDING");
    }

    [Fact]
    public async Task Staff_can_view_order_detail_of_any_customer()
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var detail = await ApiTestHelper.GetDataAsync(_staff, $"/api/v1/orders/{orderId}");

        detail.GetProperty("id").GetInt64().Should().Be(orderId);
    }

    // ---------------------------------------------------------------------
    // Khách hàng: không gọi được thao tác của nhân viên
    // ---------------------------------------------------------------------

    [Theory]
    [InlineData("confirm")]
    [InlineData("ship")]
    [InlineData("deliver")]
    [InlineData("delivery-failed")]
    public async Task Customer_cannot_run_staff_transitions_even_on_own_order(string action)
    {
        var orderId = await CreateOrderForCustomerAAsync();

        var (status, _) = await ApiTestHelper.SendAsync(
            _customerA, HttpMethod.Post, $"/api/v1/orders/{orderId}/{action}",
            new { note = "x", collectedAmount = 1, reason = "x", cancelOrder = false });

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Customer_cannot_view_cod_collections()
    {
        var (status, _) = await ApiTestHelper.SendAsync(_customerA, HttpMethod.Get, "/api/v1/admin/orders/cod-collections");

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------------
    // Chưa đăng nhập
    // ---------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "/api/v1/cart")]
    [InlineData("GET", "/api/v1/orders")]
    [InlineData("GET", "/api/v1/orders/1")]
    [InlineData("POST", "/api/v1/orders/checkout")]
    [InlineData("POST", "/api/v1/orders/1/cancel")]
    public async Task Anonymous_requests_are_rejected_with_401(string method, string url)
    {
        using var anonymous = _factory.CreateClient();

        var body = method == "POST" ? new { reason = "x" } : null;
        var (status, _) = await ApiTestHelper.SendAsync(anonymous, new HttpMethod(method), url, body);

        status.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------------------------------------------------------------------
    // Lưu người thao tác vào lịch sử trạng thái
    // ---------------------------------------------------------------------

    [Fact]
    public async Task Status_history_records_who_changed_the_order()
    {
        var order = await CheckoutForCustomerAAsync();
        var orderId = order.GetProperty("id").GetInt64();
        var customerId = order.GetProperty("customerId").GetInt64();
        var staffId = (await ApiTestHelper.GetDataAsync(_staff, "/api/v1/me")).GetProperty("id").GetInt64();

        var (confirmStatus, _) = await ApiTestHelper.SendAsync(
            _staff, HttpMethod.Post, $"/api/v1/orders/{orderId}/confirm", new { note = "Xác nhận" });
        confirmStatus.Should().Be(HttpStatusCode.OK);

        var detail = await ApiTestHelper.GetDataAsync(_customerA, $"/api/v1/orders/{orderId}");
        var histories = detail.GetProperty("statusHistories").EnumerateArray().ToList();

        var created = histories.Single(h => h.GetProperty("toStatus").GetString() == "PENDING");
        var confirmed = histories.Single(h => h.GetProperty("toStatus").GetString() == "CONFIRMED");

        created.GetProperty("changedBy").GetInt64().Should().Be(customerId);
        confirmed.GetProperty("changedBy").GetInt64().Should().Be(staffId);
    }

    [Fact]
    public async Task Cancellation_by_customer_is_recorded_with_customer_id()
    {
        var order = await CheckoutForCustomerAAsync();
        var orderId = order.GetProperty("id").GetInt64();
        var customerId = order.GetProperty("customerId").GetInt64();

        var (status, body) = await ApiTestHelper.SendAsync(
            _customerA, HttpMethod.Post, $"/api/v1/orders/{orderId}/cancel", new { reason = "Không còn nhu cầu." });
        status.Should().Be(HttpStatusCode.OK);

        var cancelled = body.GetProperty("data").GetProperty("statusHistories").EnumerateArray()
            .Single(h => h.GetProperty("toStatus").GetString() == "CANCELLED");

        cancelled.GetProperty("changedBy").GetInt64().Should().Be(customerId);
    }

    // ---------------------------------------------------------------------

    private static readonly object ValidCheckoutBody = new
    {
        receiverName = "Nguyễn Văn Khách",
        receiverPhone = "0912345678",
        shippingAddress = "123 Nguyễn Huệ, Quận 1, TP.HCM"
    };

    private async Task<JsonElement> CheckoutForCustomerAAsync()
    {
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(_customerA);
        return await ApiTestHelper.CheckoutAsync(_customerA, variantId);
    }

    private async Task<long> CreateOrderForCustomerAAsync()
    {
        var order = await CheckoutForCustomerAAsync();
        return order.GetProperty("id").GetInt64();
    }
}
