using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Domain.Enums;
using PhoneStore.Modules.Order.Infrastructure.Persistence;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class QrPaymentApiTests(PhoneStoreApiFactory factory)
{
    [Fact]
    public async Task Customer_receives_order_specific_qr_and_cannot_read_others_or_confirm_money()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var other = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var anonymous = factory.CreateClient();
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        var payment = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        payment.GetProperty("accountNumber").GetString().Should().Be("0123456789");
        payment.GetProperty("accountName").GetString().Should().Be("TEST ACCOUNT");
        payment.GetProperty("amount").GetInt64().Should().Be(order.GetProperty("totalAmount").GetInt64());
        payment.GetProperty("transferReference").GetString().Should().MatchRegex("^PS[A-F0-9]{20}$");
        payment.GetProperty("qrImageDataUrl").GetString().Should().StartWith("data:image/png;base64,");
        payment.GetProperty("paymentStatus").GetString().Should().Be("UNPAID");
        (await owner.GetAsync($"/api/v1/orders/{id}/payment")).Headers.CacheControl!.NoStore.Should().BeTrue();
        (await other.GetAsync($"/api/v1/orders/{id}/payment")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await anonymous.GetAsync($"/api/v1/orders/{id}/payment")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await owner.PostAsJsonAsync($"/api/v1/orders/{id}/payment/confirm", new { amount = payment.GetProperty("amount").GetInt64(), bankTransactionId = "TX-CUSTOMER" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await owner.GetAsync("/api/v1/admin/orders/qr-payments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_reconciles_exact_amount_idempotently_and_qr_delivery_never_collects_cod()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(factory);
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        var amount = order.GetProperty("totalAmount").GetInt64();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/confirm", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Confirm(staff, id, amount - 1, NewBankId())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Confirm(staff, id, amount + 1, NewBankId())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var bankId = NewBankId();
        var confirmed = await Confirm(staff, id, amount, bankId);
        confirmed.StatusCode.Should().Be(HttpStatusCode.OK, await confirmed.Content.ReadAsStringAsync());
        (await Confirm(staff, id, amount, bankId.ToLowerInvariant())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Confirm(staff, id, amount, NewBankId())).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var paid = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        paid.GetProperty("receipts").GetArrayLength().Should().Be(1);
        var collectedAt = paid.GetProperty("collectedAt").GetString();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/confirm", new { })).EnsureSuccessStatusCode();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/ship", new { carrier = "Test", trackingNumber = "QR-TEST" })).EnsureSuccessStatusCode();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/deliver", new { collectedAmount = amount })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/deliver", new { collectedAmount = 0 })).EnsureSuccessStatusCode();
        var delivered = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}");
        delivered.GetProperty("status").GetString().Should().Be("DELIVERED");
        delivered.GetProperty("paymentStatus").GetString().Should().Be("PAID");
        delivered.GetProperty("collectedAmount").GetInt64().Should().Be(amount);
        delivered.GetProperty("collectedAt").GetString().Should().Be(collectedAt);
        using var scope = factory.Services.CreateScope();
        var auditChanges = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditLogs
            .Where(x => x.Action == "BankTransferReconciled").Select(x => x.ChangesJson).ToListAsync();
        auditChanges.Should().Contain(x => x.Contains(bankId));
        var cod = await ApiTestHelper.GetDataAsync(staff, "/api/v1/admin/orders/cod-collections?pageSize=100");
        cod.GetProperty("items").EnumerateArray().Should().NotContain(x => x.GetProperty("orderId").GetInt64() == id);
    }

    [Fact]
    public async Task Paid_cancellation_waits_for_refund_and_records_refund_once()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(factory);
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        var amount = order.GetProperty("totalAmount").GetInt64();
        var paymentId = NewBankId();
        (await Confirm(staff, id, amount, paymentId)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync($"/api/v1/orders/{id}/cancel", new { reason = "Refund test" })).EnsureSuccessStatusCode();
        await OutboxTestHelper.WaitForOrderAsync(factory, id);
        var payment = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        payment.GetProperty("paymentStatus").GetString().Should().Be("REFUND_PENDING");
        (payment.TryGetProperty("qrImageDataUrl", out var image) && image.ValueKind != JsonValueKind.Null).Should().BeFalse();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/payment/refund", new { amount, bankTransactionId = paymentId })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var refundId = NewBankId();
        (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/payment/refund", new { amount = amount - 1, bankTransactionId = refundId })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await owner.PostAsJsonAsync($"/api/v1/orders/{id}/payment/refund", new { amount, bankTransactionId = refundId })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        for (var repeat = 0; repeat < 2; repeat++)
            (await staff.PostAsJsonAsync($"/api/v1/orders/{id}/payment/refund", new { amount, bankTransactionId = refundId })).EnsureSuccessStatusCode();
        payment = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        payment.GetProperty("paymentStatus").GetString().Should().Be("REFUNDED");
        payment.GetProperty("receipts").GetArrayLength().Should().Be(2);
        (await Confirm(staff, id, amount, paymentId)).EnsureSuccessStatusCode();
        (await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment")).GetProperty("paymentStatus").GetString().Should().Be("REFUNDED");
    }

    [Fact]
    public async Task Same_bank_transaction_cannot_pay_two_orders_even_with_concurrent_requests()
    {
        using var first = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var second = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(factory);
        var a = await CheckoutQr(first);
        var b = await CheckoutQr(second);
        var bankId = NewBankId();
        var responses = await Task.WhenAll(
            Confirm(staff, a.GetProperty("id").GetInt64(), a.GetProperty("totalAmount").GetInt64(), bankId),
            Confirm(staff, b.GetProperty("id").GetInt64(), b.GetProperty("totalAmount").GetInt64(), bankId));
        responses.Count(x => x.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(x => x.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<OrderDbContext>().BankTransferReceipts.CountAsync(x => x.BankTransactionId == bankId)).Should().Be(1);
    }

    [Fact]
    public async Task Cancelled_unpaid_order_cannot_be_marked_paid()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(factory);
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        (await owner.PostAsJsonAsync($"/api/v1/orders/{id}/cancel", new { reason = "No payment" })).EnsureSuccessStatusCode();
        (await Confirm(staff, id, order.GetProperty("totalAmount").GetInt64(), NewBankId())).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var payment = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        (payment.TryGetProperty("qrImageDataUrl", out var image) && image.ValueKind != JsonValueKind.Null).Should().BeFalse();
    }

    [Fact]
    public async Task Concurrent_cancel_with_stale_state_cannot_lose_received_payment()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(factory);
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        using var staleScope = factory.Services.CreateScope();
        var staleDatabase = staleScope.ServiceProvider.GetRequiredService<OrderDbContext>();
        var staleOrder = await staleDatabase.Orders.SingleAsync(x => x.Id == id);
        (await Confirm(staff, id, order.GetProperty("totalAmount").GetInt64(), NewBankId())).EnsureSuccessStatusCode();
        staleOrder.Cancel("Stale cancellation");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleDatabase.SaveChangesAsync());
        var paid = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        paid.GetProperty("orderStatus").GetString().Should().Be("PENDING");
        paid.GetProperty("paymentStatus").GetString().Should().Be("PAID");
        (await owner.PostAsJsonAsync($"/api/v1/orders/{id}/cancel", new { reason = "Retry with latest state" })).EnsureSuccessStatusCode();
        (await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment")).GetProperty("paymentStatus").GetString().Should().Be("REFUND_PENDING");
    }

    [Fact]
    public async Task Disabled_qr_rejects_checkout_without_converting_cart()
    {
        using var clone = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.PostConfigure<BankTransferOptions>(options => options.Enabled = false)));
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var token = owner.DefaultRequestHeaders.Authorization;
        using var disabledClient = clone.CreateClient();
        disabledClient.DefaultRequestHeaders.Authorization = token;
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(owner);
        (await owner.PostAsJsonAsync("/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 })).EnsureSuccessStatusCode();
        var response = await disabledClient.PostAsJsonAsync("/api/v1/orders/checkout", Request());
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApiTestHelper.GetDataAsync(owner, "/api/v1/cart")).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Gateway_retries_must_match_exact_amount_and_invoice()
    {
        using var owner = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var order = await CheckoutQr(owner);
        var id = order.GetProperty("id").GetInt64();
        var amount = order.GetProperty("totalAmount").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var details = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{id}/payment");
        using var scope = factory.Services.CreateScope();
        var service = ActivatorUtilities.CreateInstance<PaymentService>(scope.ServiceProvider,
            Microsoft.Extensions.Options.Options.Create(new SePayOptions { Enabled = true }));
        var notification = new SePayGatewayIpn
        {
            NotificationType = "ORDER_PAID",
            Order = new() { Status = "CAPTURED", Currency = "VND", Amount = amount,
                InvoiceNumber = details.GetProperty("transferReference").GetString() },
            Transaction = new() { Id = NewBankId(), Type = "PAYMENT", Status = "APPROVED",
                Currency = "VND", PaymentMethod = "BANK_TRANSFER", Amount = amount }
        };
        Assert.True(await service.ReconcileSePayGatewayAsync(notification, default));
        Assert.True(await service.ReconcileSePayGatewayAsync(notification, default));
        notification.Transaction.Amount = amount + ".5";
        Assert.False(await service.ReconcileSePayGatewayAsync(notification, default));
        notification.Transaction.Amount = amount;
        notification.Order.Amount = "1";
        Assert.False(await service.ReconcileSePayGatewayAsync(notification, default));
        notification.Order.Amount = amount;
        var other = await CheckoutQr(owner);
        var otherDetails = await ApiTestHelper.GetDataAsync(owner, $"/api/v1/orders/{other.GetProperty("id").GetInt64()}/payment");
        notification.Order.InvoiceNumber = otherDetails.GetProperty("transferReference").GetString();
        Assert.False(await service.ReconcileSePayGatewayAsync(notification, default));
    }

    private async Task<JsonElement> CheckoutQr(HttpClient client)
    {
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(client);
        (await client.PostAsJsonAsync("/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 })).EnsureSuccessStatusCode();
        var result = await client.PostAsJsonAsync("/api/v1/orders/checkout", Request());
        result.StatusCode.Should().Be(HttpStatusCode.Created, await result.Content.ReadAsStringAsync());
        return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    private static object Request() => new { receiverName = "QR Test", receiverPhone = "0912345678", shippingAddress = "123 Test Street", paymentMethod = "QR", totalAmount = 1 };
    private static string NewBankId() => "TEST-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
    private static Task<HttpResponseMessage> Confirm(HttpClient client, long orderId, long amount, string bankId) =>
        client.PostAsJsonAsync($"/api/v1/orders/{orderId}/payment/confirm", new { amount, bankTransactionId = bankId });
}
