using Microsoft.AspNetCore.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Contracts.Cart;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Contracts.Inventory;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using PhoneStore.Modules.Inventory.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Services;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;

namespace PhoneStore.IntegrationTests;

// Deliberately has no Authorize attribute; only loaded by the test factory.
[ApiController]
[Route("test/security-default")]
public sealed class SecurityProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok();
}

[Collection(ApiTestCollection.Name)]
public class SecurityAuditAndTransactionsTests(PhoneStoreApiFactory factory)
{
    [Fact]
    public async Task Default_policy_protects_new_endpoints_and_public_catalog_and_health_stay_accessible()
    {
        using var anonymous = factory.CreateClient();
        (await anonymous.GetAsync("/test/security-default")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync("/health")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await anonymous.GetAsync("/api/v1/products")).StatusCode.Should().Be(HttpStatusCode.OK);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        (await customer.GetAsync("/test/security-default")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Audit_and_metrics_are_admin_only_and_metrics_are_prometheus_text()
    {
        // Scrape the server-side request histogram through the same HTTP server as production.
        using var server = factory.WithWebHostBuilder(_ => { });
        server.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        using var anonymous = server.CreateClient();
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(server);
        using var staff = await AuthTestHelper.CreateAuthenticatedStaffAsync(server);
        using var admin = await AuthTestHelper.CreateAuthenticatedAdminAsync(server);
        foreach (var path in new[] { "/api/v1/admin/audit-logs", "/metrics" })
        {
            (await anonymous.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await customer.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await staff.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await admin.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        var metrics = await admin.GetStringAsync("/metrics");
        metrics.Should().Contain("# TYPE").And.Contain("http_server_request_duration");
    }

    [Fact]
    public async Task Role_lock_and_password_reset_are_audited_without_secrets()
    {
        using var admin = await AuthTestHelper.CreateAuthenticatedAdminAsync(factory);
        var created = await admin.PostAsJsonAsync("/api/v1/admin/staff", new
        {
            email = AuthTestHelper.NewEmail(), password = "Staff@123", fullName = "Audit Test", role = "STAFF"
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt64();
        (await admin.PatchAsJsonAsync($"/api/v1/admin/staff/{id}/role", new { role = "ADMIN" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PatchAsJsonAsync($"/api/v1/admin/staff/{id}/lock", new { isLocked = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync($"/api/v1/admin/staff/{id}/reset-password", new { newPassword = "Reset@123" })).StatusCode.Should().Be(HttpStatusCode.OK);
        using var scope = factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditLogs.Where(x => x.EntityId == id.ToString() && x.EntityType == "users").ToListAsync();
        logs.Select(x => x.Action).Should().Contain(["UserRoleChanged", "UserLockChanged", "UserPasswordChanged"]);
        logs.Should().OnlyContain(x => x.ActorId != null && x.RequestId != null);
        var json = JsonSerializer.Serialize(logs);
        json.Should().NotContain("Staff@123").And.NotContain("Reset@123").And.NotContain("PasswordHash").And.NotContain("$2");
    }

    [Fact]
    public async Task Price_delete_and_cod_actions_are_audited_and_rolled_back_with_business_data()
    {
        using var admin = await AuthTestHelper.CreateAuthenticatedAdminAsync(factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var categoryId = await ApiTestHelper.GetCategoryIdWithProductsAsync(admin);
        var brandId = await ApiTestHelper.GetBrandIdWithProductsAsync(admin);
        var sku = $"AUDIT-{Guid.NewGuid():N}";
        var created = await admin.PostAsJsonAsync("/api/v1/admin/products", new
        {
            categoryId, brandId, name = "Audit product", description = "Audit coverage", specificationsJson = "{}",
            variants = new[] { new { sku, color = "Black", capacity = "128GB", price = 1000000, stockQuantity = 10 } }
        });
        created.EnsureSuccessStatusCode();
        var product = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var productId = product.GetProperty("id").GetInt64();
        var variantId = product.GetProperty("variants")[0].GetProperty("id").GetInt64();
        (await admin.PutAsJsonAsync($"/api/v1/admin/products/variants/{variantId}", new { sku, color = "Black", capacity = "128GB", price = 1200000, isActive = true })).EnsureSuccessStatusCode();
        var order = await ApiTestHelper.CheckoutAsync(customer, variantId);
        var orderId = order.GetProperty("id").GetInt64();
        (await admin.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/v1/orders/{orderId}/ship", new { carrier = "Test", trackingNumber = "AUDIT" })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/v1/orders/{orderId}/deliver", new { collectedAmount = order.GetProperty("totalAmount").GetInt64() })).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/v1/admin/products/{productId}")).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var audit = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            (await audit.AuditLogs.AnyAsync(x => x.EntityType == "product_variants" && x.EntityId == variantId.ToString() && x.Action == "ProductPriceChanged")).Should().BeTrue();
            (await audit.AuditLogs.AnyAsync(x => x.EntityType == "products" && x.EntityId == productId.ToString() && x.Action == "ProductDeleted")).Should().BeTrue();
            (await audit.AuditLogs.AnyAsync(x => x.EntityType == "orders" && x.EntityId == orderId.ToString() && x.Action == "CodCollected")).Should().BeTrue();
            var transaction = scope.ServiceProvider.GetRequiredService<ICheckoutTransaction>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.ExecuteAsync<int>(async () =>
            {
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                var variant = await catalog.ProductVariants.SingleAsync(x => x.Id == variantId);
                variant.UpdatePrice(9999999);
                await catalog.SaveChangesAsync();
                throw new InvalidOperationException("Rollback audit and price together");
            }));
        }
        using var verification = factory.Services.CreateScope();
        var logs = verification.ServiceProvider.GetRequiredService<AuditDbContext>();
        (await logs.AuditLogs.CountAsync(x => x.EntityType == "product_variants" && x.EntityId == variantId.ToString() && x.Action == "ProductPriceChanged")).Should().Be(1);
        (await verification.ServiceProvider.GetRequiredService<CatalogDbContext>().ProductVariants.Where(x => x.Id == variantId).Select(x => x.Price).SingleAsync()).Should().Be(1200000);
    }

    [Fact]
    public async Task Checkout_rolls_back_order_stock_and_cart_if_conversion_fails()
    {
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(customer);
        (await customer.PostAsJsonAsync("/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 })).EnsureSuccessStatusCode();
        var cart = await ApiTestHelper.GetDataAsync(customer, "/api/v1/cart");
        var cartId = cart.GetProperty("id").GetInt64();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var cartDatabase = services.GetRequiredService<CartDbContext>();
        var userId = await cartDatabase.Carts.Where(x => x.Id == cartId).Select(x => x.UserId).SingleAsync()
            ?? throw new InvalidOperationException("Expected an authenticated customer's cart.");
        var inventory = services.GetRequiredService<InventoryDbContext>();
        var before = await inventory.ProductStocks.AsNoTracking().Where(x => x.ProductVariantId == variantId).Select(x => x.StockQuantity).SingleAsync();
        var service = new OrderService(services.GetRequiredService<IOrderRepository>(),
            new FailingCart(services.GetRequiredService<ICartContract>()),
            services.GetRequiredService<IProductPricingContract>(), services.GetRequiredService<IInventoryContract>(),
            services.GetRequiredService<IFlashSaleContract>(), services.GetRequiredService<ICheckoutTransaction>(),
            services.GetRequiredService<IAuthorizationService>(),
            services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PhoneStore.Modules.Order.Application.Payments.BankTransferOptions>>());
        var request = new CheckoutRequest("Rollback", "0912345678", "123 Test", null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CheckoutAsync(userId, request));
        using var verification = factory.Services.CreateScope();
        (await verification.ServiceProvider.GetRequiredService<OrderDbContext>().Orders.AnyAsync(x => x.CartId == cartId)).Should().BeFalse();
        (await verification.ServiceProvider.GetRequiredService<InventoryDbContext>().ProductStocks.Where(x => x.ProductVariantId == variantId).Select(x => x.StockQuantity).SingleAsync()).Should().Be(before);
        (await verification.ServiceProvider.GetRequiredService<CartDbContext>().Carts.Where(x => x.Id == cartId).Select(x => x.Status.ToString()).SingleAsync()).Should().Be("ACTIVE");
    }

    [Fact]
    public async Task Concurrent_checkout_of_one_cart_creates_only_one_order()
    {
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(customer);
        (await customer.PostAsJsonAsync("/api/v1/cart/items", new { productVariantId = variantId, quantity = 1 })).EnsureSuccessStatusCode();
        var cartId = (await ApiTestHelper.GetDataAsync(customer, "/api/v1/cart")).GetProperty("id").GetInt64();
        var request = new { receiverName = "Concurrent checkout", receiverPhone = "0912345678", shippingAddress = "123 Test" };
        var responses = await Task.WhenAll(customer.PostAsJsonAsync("/api/v1/orders/checkout", request),
            customer.PostAsJsonAsync("/api/v1/orders/checkout", request));
        responses.Count(x => x.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Should().OnlyContain(x => x.StatusCode == HttpStatusCode.Created
            || x.StatusCode == HttpStatusCode.BadRequest || x.StatusCode == HttpStatusCode.Conflict);
        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<OrderDbContext>().Orders.CountAsync(x => x.CartId == cartId)).Should().Be(1);
    }

    [Fact]
    public async Task Worker_retries_failure_and_replayed_order_does_not_restore_stock_twice()
    {
        await OutboxTestHelper.WaitForPendingAsync(factory);
        using var customer = await AuthTestHelper.CreateAuthenticatedCustomerAsync(factory);
        var (variantId, _, _) = await ApiTestHelper.GetFirstVariantAsync(customer);
        var order = await ApiTestHelper.CheckoutAsync(customer, variantId, 2);
        var orderId = order.GetProperty("id").GetInt64();
        int reserved;
        using (var scope = factory.Services.CreateScope())
            reserved = await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().ProductStocks
                .Where(x => x.ProductVariantId == variantId).Select(x => x.StockQuantity).SingleAsync();
        FailOnceOrderCancelledHandler.Orders[orderId] = 0;
        (await customer.PostAsJsonAsync($"/api/v1/orders/{orderId}/cancel", new { reason = "Retry test" })).EnsureSuccessStatusCode();
        await OutboxTestHelper.WaitForOrderAsync(factory, orderId);
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
            var message = await database.OutboxMessages.SingleAsync(x => x.OrderId == orderId);
            message.Attempts.Should().Be(1);
            // Replay the actual handler contract, as after a redelivery/restart.
            await scope.ServiceProvider.GetRequiredService<IInventoryContract>()
                .RestoreStockAsync([new StockChangeItem(variantId, 2)], orderId);
        }
        using var check = factory.Services.CreateScope();
        var inventory = check.ServiceProvider.GetRequiredService<InventoryDbContext>();
        (await inventory.ProductStocks.Where(x => x.ProductVariantId == variantId).Select(x => x.StockQuantity).SingleAsync()).Should().Be(reserved + 2);
        (await inventory.StockMovements.CountAsync(x => x.OrderId == orderId && x.Type == PhoneStore.Modules.Inventory.Domain.Entities.StockMovementType.RESTORE)).Should().Be(1);
    }

    private sealed class FailingCart(ICartContract inner) : ICartContract
    {
        public Task<CartSnapshot?> GetActiveCartAsync(long userId, CancellationToken cancellationToken = default) => inner.GetActiveCartAsync(userId, cancellationToken);
        public Task MarkAsConvertedAsync(long cartId, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Injected cart failure");
    }
}
