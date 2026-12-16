using Serilog;
using Serilog.Formatting.Compact;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using PhoneStore.Modules.Cart.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Inventory.Infrastructure.Persistence;
using PhoneStore.BuildingBlocks;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Infrastructure.Storage;
using PhoneStore.BuildingBlocks.Infrastructure.Web;
using PhoneStore.BuildingBlocks.Validation;
using PhoneStore.Api.Seeding;
using PhoneStore.Modules.Cart;
using PhoneStore.Modules.Catalog;
using PhoneStore.Modules.Identity;
using PhoneStore.Modules.Inventory;
using PhoneStore.Modules.Order;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((context, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter()));
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("PhoneStore.Api"))
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation()
        .AddMeter("System.Runtime", "Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel")
        .AddPrometheusExporter());

// Bảo mật: không lộ "Server: Kestrel" trong response.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

if (!builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("Authentication:AllowDevelopmentSigningKey"))
{
    throw new InvalidOperationException("Khóa ký tạm chỉ được bật trong môi trường Development.");
}

// N2LHTBLTT-14: Swagger, Validation và Global Exception Handling.
builder.Services.AddAppSwagger("PhoneStore API", "v1");
builder.Services.AddBuildingBlocksValidation(
    typeof(BuildingBlocksRegistration),
    typeof(IdentityModuleRegistration),
    typeof(CatalogModuleRegistration),
    typeof(CartModuleRegistration),
    typeof(OrderModuleRegistration),
    typeof(InventoryModuleRegistration));

// Register BuildingBlocks (Mediator, Event Bus, Shared Kernel)
// Lưu ý: MediatR phải scan cả các module, nên truyền marker type của từng module vào đây.
builder.Services.AddBuildingBlocks(
    builder.Configuration,
    typeof(BuildingBlocksRegistration),
    typeof(IdentityModuleRegistration),
    typeof(CatalogModuleRegistration),
    typeof(CartModuleRegistration),
    typeof(OrderModuleRegistration),
    typeof(InventoryModuleRegistration));

// N2LHTBLTT-30: Đăng ký MinIO Storage Service.
builder.Services.Configure<MinioStorageOptions>(builder.Configuration.GetSection(MinioStorageOptions.SectionName));
builder.Services.AddSingleton<IFileStorageService, MinioStorageService>();

// Register Modules (Modular Monolith)
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddCatalogModule(builder.Configuration);
builder.Services.AddCartModule(builder.Configuration);
builder.Services.AddOrderModule(builder.Configuration);
builder.Services.AddInventoryModule(builder.Configuration);

// Health Checks: /health/live (tiến trình sống) và /health/ready (kiểm tra PostgreSQL + MinIO).
builder.Services.AddHttpClient("minio-health", c => c.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: ["db", "ready"])
    .AddCheck<MinioHealthCheck>("minio", tags: ["ready"]);

// CORS
// Cookie chỉ được chia sẻ với frontend có origin được cấu hình rõ ràng.
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowApp", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        policy.AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});

builder.Services.AddTrustedProxyHeaders(builder.Configuration);

var app = builder.Build();

// Chỉ nhận X-Forwarded-For/Proto từ mạng proxy được cấu hình.
app.UseForwardedHeaders();
app.UseSerilogRequestLogging();

if (app.Environment.IsProduction())
{
    app.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.Always });
}

// N2LHTBLTT-40: Seed dữ liệu tối thiểu cho môi trường local (idempotent).
// N2LHTBLTT-41: Môi trường Production dùng cờ cấu hình để bật/tắt migration và seed,
// vì migration cần chạy khi DB đã sẵn sàng (thường là job riêng trước khi restart API).
var migrateOnly = args.Contains("--migrate-only");
var autoMigrate = migrateOnly || app.Configuration.GetValue("Database:AutoMigrate", app.Environment.IsDevelopment());
var autoSeed = !migrateOnly && app.Configuration.GetValue("Database:AutoSeed", app.Environment.IsDevelopment());
// Dữ liệu mẫu phong phú (nhiều sản phẩm, ảnh, tồn kho) cho demo — mặc định tắt để test không bị ảnh hưởng.
var autoSeedSample = !migrateOnly && app.Configuration.GetValue("Database:AutoSeedSample", false);

if (autoMigrate)
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    await services.GetRequiredService<AuditDbContext>().Database.MigrateAsync();
    await services.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    await services.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await services.GetRequiredService<CartDbContext>().Database.MigrateAsync();
    await services.GetRequiredService<OrderDbContext>().Database.MigrateAsync();
    await services.GetRequiredService<InventoryDbContext>().Database.MigrateAsync();
}

if (migrateOnly)
{
    app.Logger.LogInformation("Database migration completed (--migrate-only). Exiting.");
    return;
}

if (autoSeed)
{
    await DatabaseSeeder.SeedAsync(app.Services);
}

if (autoSeedSample)
{
    await SampleDataSeeder.SeedAsync(app.Services);
}

// Lịch flash sale mẫu cho demo — mặc định tắt để không đổi giá sản phẩm khi chạy test.
if (app.Configuration.GetValue("Database:AutoSeedFlashSale", false))
{
    await FlashSaleSeeder.SeedAsync(app.Services);
}

// Bảo mật: trên Production, khoá tài khoản mẫu còn dùng mật khẩu công khai (xem DefaultCredentialGuard).
if (app.Environment.IsProduction())
{
    await DefaultCredentialGuard.EnforceAsync(app.Services, app.Configuration, app.Logger);
}

// Tài khoản khách công khai (guest@phonestore.vn) — chỉ khi DB đã được migrate/seed bởi app.
if (autoSeed || autoMigrate)
{
    await GuestAccountSeeder.EnsureAsync(app.Services);
}

// N2LHTBLTT-41: Swagger bật theo cấu hình để dùng được trên môi trường demo/staging.
// Ở Development Swagger chiếm root ("/") cho tiện; ở Production phải để prefix
// "swagger" vì root dành cho storefront SPA.
var swaggerEnabled = app.Configuration.GetValue("Swagger:Enabled", app.Environment.IsDevelopment());
if (swaggerEnabled)
{
    var swaggerRoutePrefix = app.Environment.IsDevelopment() ? string.Empty : "swagger";

    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        // UseSwagger phục vụ OpenAPI JSON tại /swagger/v1/swagger.json.
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "PhoneStore API v1");
        c.RoutePrefix = swaggerRoutePrefix;
    });
}

// N2LHTBLTT-41: Phục vụ SPA storefront (wwwroot) — chạy trước khi routing API.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseMiddleware<AppExceptionMiddleware>();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1/auth")
        || context.Request.Path.StartsWithSegments("/api/v1/me")
        || context.Request.Path.StartsWithSegments("/api/v1/admin/staff")
        || context.Request.Path.StartsWithSegments("/api/v1/admin/customers")
        || context.Request.Path.StartsWithSegments("/api/v1/admin/audit"))
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }
    await next(context);
});
app.UseCors("AllowApp");

// Exception middleware bao cả xác thực vì việc kiểm tra phiên có truy vấn DB.
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// N2LHTBLTT-38: Bảo vệ CSRF cho các endpoint dùng cookie để xác thực.
app.UseMiddleware<CsrfProtectionMiddleware>();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

static Task WriteHealthResponseAsync(HttpContext ctx, HealthReport report)
{
    ctx.Response.ContentType = "application/json; charset=utf-8";
    var payload = new
    {
        status = report.Status.ToString(),
        timestamp = DateTimeOffset.UtcNow,
        architecture = "Modular Monolith (.NET 10)",
        modules = new[] { "Identity", "Catalog", "Cart", "Order", "Inventory" },
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description
        })
    };
    return ctx.Response.WriteAsJsonAsync(payload);
}

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync
}).AllowAnonymous();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("db"),
    ResponseWriter = WriteHealthResponseAsync
}).AllowAnonymous();

app.MapPrometheusScrapingEndpoint("/metrics")
    .RequireAuthorization(AuthorizationPolicies.RequireAdmin);
app.MapControllers();

// N2LHTBLTT-41: Fallback SPA — mọi đường dẫn không phải API/static đều trả index.html
// để frontend dùng History API routing hoạt động khi người dùng F5 hoặc deep-link.
app.MapFallback(async context =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    var indexFile = Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html");
    if (!File.Exists(indexFile))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.SendFileAsync(indexFile);
}).AllowAnonymous();

app.Run();

public partial class Program { }

file sealed class PostgresHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var canConnect = await db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("PostgreSQL OK")
                : HealthCheckResult.Unhealthy("Không kết nối được PostgreSQL");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Lỗi kết nối PostgreSQL", ex);
        }
    }
}

file sealed class MinioHealthCheck(IOptions<MinioStorageOptions> options, IHttpClientFactory httpClientFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var minioOpts = options.Value;
        if (string.IsNullOrWhiteSpace(minioOpts.Endpoint) || string.IsNullOrWhiteSpace(minioOpts.AccessKey))
        {
            return HealthCheckResult.Healthy("MinIO chưa cấu hình (bỏ qua)");
        }

        try
        {
            var client = httpClientFactory.CreateClient("minio-health");
            using var res = await client.GetAsync($"{minioOpts.Endpoint.TrimEnd('/')}/minio/health/live", cancellationToken);
            return res.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("MinIO OK")
                : HealthCheckResult.Unhealthy($"MinIO HTTP {(int)res.StatusCode}");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Lỗi kết nối MinIO", ex);
        }
    }
}
