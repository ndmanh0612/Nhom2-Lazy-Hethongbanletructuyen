using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Catalog.Application.Services;
using static PhoneStore.IntegrationTests.ApiTestHelper;

namespace PhoneStore.IntegrationTests;

/// <summary>
/// Flash sale theo khung giờ: áp giá flash khi checkout, giới hạn mỗi người, hết suất về giá thường,
/// hoàn suất khi huỷ đơn và phân quyền quản lý.
/// Mỗi test dọn bảng flash sale trước và sau khi chạy vì mỗi phiên bản chỉ có một dòng cho mỗi khung giờ.
/// </summary>
[Collection(ApiTestCollection.Name)]
public class FlashSaleTests : IAsyncLifetime
{
    private readonly PhoneStoreApiFactory _factory;

    public FlashSaleTests(PhoneStoreApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => ClearFlashSaleAsync();

    public Task DisposeAsync() => ClearFlashSaleAsync();

    private static int CurrentSlot() => FlashSaleSchedule.Current(DateTimeOffset.UtcNow).SlotHour;

    /// <summary>Khung ngay sau khung hiện tại (luôn nằm trong các khung được hiển thị).</summary>
    private static int OtherSlot() => FlashSaleSchedule.Next(FlashSaleSchedule.Current(DateTimeOffset.UtcNow)).SlotHour;

    private static async Task<(long VariantId, long Price)> GetVariantAsync(HttpClient client)
    {
        var (variantId, price, _) = await GetFirstVariantAsync(client);
        return (variantId, price);
    }

    private Task ClearFlashSaleAsync() => WithCatalogDbAsync(_factory, async db =>
    {
        // Xoá dòng flash sale (bộ đếm, lịch sử giữ suất, nhắc tôi xoá theo cascade) để test độc lập nhau.
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.flash_sale_items");
        return true;
    });

    private async Task<long> CreateFlashItemAsync(
        HttpClient staff, long variantId, int slotHour, long flashPrice, int quota, int perUserLimit = 1)
    {
        var (status, body) = await SendAsync(staff, HttpMethod.Post, "/api/v1/staff/flash-sales/items",
            new { productVariantId = variantId, slotHour, flashPrice, quota, perUserLimit });
        status.Should().Be(HttpStatusCode.Created, body.ToString());
        return body.GetProperty("data").GetProperty("id").GetInt64();
    }

    private static async Task<int> GetSoldAsync(HttpClient client, long itemId)
    {
        var data = await GetDataAsync(client, "/api/v1/flash-sales");
        var item = data.GetProperty("items").EnumerateArray().First(i => i.GetProperty("id").GetInt64() == itemId);
        return item.GetProperty("sold").GetInt32();
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> CheckoutCartAsync(HttpClient client)
        => SendAsync(client, HttpMethod.Post, "/api/v1/orders/checkout", new
        {
            receiverName = "Nguyễn Văn Khách",
            receiverPhone = "0912345678",
            shippingAddress = "123 Nguyễn Huệ, Quận 1, TP.HCM"
        });

    [Fact]
    public async Task Checkout_uses_flash_price_and_counts_sold()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        var flashPrice = price / 2;
        var itemId = await CreateFlashItemAsync(staff, variantId, CurrentSlot(), flashPrice, quota: 5);

        var order = await CheckoutAsync(customer, variantId);

        order.GetProperty("items")[0].GetProperty("unitPrice").GetInt64().Should().Be(flashPrice);
        (await GetSoldAsync(customer, itemId)).Should().Be(1);
    }

    [Fact]
    public async Task Product_detail_exposes_flash_price_during_the_slot()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        await CreateFlashItemAsync(staff, variantId, CurrentSlot(), price / 2, quota: 5);

        var products = await GetDataAsync(staff, "/api/v1/products?search=iPhone%2015");
        var productId = products.GetProperty("items")[0].GetProperty("id").GetInt64();
        var detail = await GetDataAsync(staff, $"/api/v1/products/{productId}");

        var variant = detail.GetProperty("variants").EnumerateArray().First(v => v.GetProperty("id").GetInt64() == variantId);
        variant.GetProperty("flashPrice").GetInt64().Should().Be(price / 2);
        variant.GetProperty("flashRemaining").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task Adding_more_than_per_user_limit_is_rejected()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        await CreateFlashItemAsync(staff, variantId, CurrentSlot(), price / 2, quota: 5, perUserLimit: 1);

        var (status, _) = await SendAsync(customer, HttpMethod.Post, "/api/v1/cart/items",
            new { productVariantId = variantId, quantity = 2 });

        status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Second_purchase_by_same_user_in_slot_is_rejected()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        await CreateFlashItemAsync(staff, variantId, CurrentSlot(), price / 2, quota: 5, perUserLimit: 1);

        await CheckoutAsync(customer, variantId);

        var add = await customer.PostAsJsonAsync("/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 }, Json);
        add.StatusCode.Should().Be(HttpStatusCode.OK);
        var (status, body) = await CheckoutCartAsync(customer);

        status.Should().Be(HttpStatusCode.Conflict);
        AssertErrorEnvelope(body, "FLASH_SALE_UNAVAILABLE");
    }

    [Fact]
    public async Task Sold_out_item_falls_back_to_normal_price()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var first = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        using var second = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        var itemId = await CreateFlashItemAsync(staff, variantId, CurrentSlot(), price / 2, quota: 1);

        var firstOrder = await CheckoutAsync(first, variantId);
        var secondOrder = await CheckoutAsync(second, variantId);

        firstOrder.GetProperty("items")[0].GetProperty("unitPrice").GetInt64().Should().Be(price / 2);
        secondOrder.GetProperty("items")[0].GetProperty("unitPrice").GetInt64().Should().Be(price);
        (await GetSoldAsync(first, itemId)).Should().Be(1);
    }

    [Fact]
    public async Task Cancelling_order_releases_flash_quota()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        var itemId = await CreateFlashItemAsync(staff, variantId, CurrentSlot(), price / 2, quota: 3);

        var order = await CheckoutAsync(customer, variantId);
        (await GetSoldAsync(customer, itemId)).Should().Be(1);

        var orderId = order.GetProperty("id").GetInt64();
        var (status, _) = await SendAsync(customer, HttpMethod.Post, $"/api/v1/orders/{orderId}/cancel",
            new { reason = "Kiểm thử hoàn suất flash sale." });
        status.Should().Be(HttpStatusCode.OK);

        // OrderCancelled đi qua Outbox: suất flash sale được hoàn bất đồng bộ bởi OutboxWorker.
        await OutboxTestHelper.WaitForOrderAsync(_factory, orderId);

        (await GetSoldAsync(customer, itemId)).Should().Be(0);
    }

    [Fact]
    public async Task Item_in_another_slot_does_not_change_price()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        await CreateFlashItemAsync(staff, variantId, OtherSlot(), price / 2, quota: 5);

        var order = await CheckoutAsync(customer, variantId);

        order.GetProperty("items")[0].GetProperty("unitPrice").GetInt64().Should().Be(price);
    }

    [Fact]
    public async Task Customer_cannot_manage_flash_items()
    {
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);

        var (status, _) = await SendAsync(customer, HttpMethod.Post, "/api/v1/staff/flash-sales/items",
            new { productVariantId = 1, slotHour = 9, flashPrice = 1000, quota = 5, perUserLimit = 1 });

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reminder_can_be_toggled_and_is_reported()
    {
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(_factory);
        var (variantId, price) = await GetVariantAsync(staff);
        var slot = OtherSlot();
        var itemId = await CreateFlashItemAsync(staff, variantId, slot, price / 2, quota: 5);

        var (setStatus, _) = await SendAsync(customer, HttpMethod.Put, $"/api/v1/flash-sales/items/{itemId}/reminder");
        setStatus.Should().Be(HttpStatusCode.NoContent);

        var data = await GetDataAsync(customer, $"/api/v1/flash-sales?slot={slot}");
        var item = data.GetProperty("items").EnumerateArray().First(i => i.GetProperty("id").GetInt64() == itemId);
        item.GetProperty("isReminded").GetBoolean().Should().BeTrue();

        var (clearStatus, _) = await SendAsync(customer, HttpMethod.Delete, $"/api/v1/flash-sales/items/{itemId}/reminder");
        clearStatus.Should().Be(HttpStatusCode.NoContent);
    }
}
