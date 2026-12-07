using Serilog;
using Serilog.Formatting.Compact;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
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

// N2LHTBLTT-40: Seed dữ liệu tối thiểu cho môi trường local (idempotent).
// N2LHTBLTT-41: Môi trường Production dùng cờ cấu hình để bật/tắt migration và seed,
// vì migration cần chạy khi DB đã sẵn sàng (thường là job riêng trước khi restart API).
var autoMigrate = app.Configuration.GetValue("Database:AutoMigrate", app.Environment.IsDevelopment());
var autoSeed = app.Configuration.GetValue("Database:AutoSeed", app.Environment.IsDevelopment());
// Dữ liệu mẫu phong phú (nhiều sản phẩm, ảnh, tồn kho) cho demo — mặc định tắt để test không bị ảnh hưởng.
var autoSeedSample = app.Configuration.GetValue("Database:AutoSeedSample", false);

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
app.UseAuthorization();
app.UseRateLimiter();

// N2LHTBLTT-38: Bảo vệ CSRF cho các endpoint dùng cookie để xác thực.
app.UseMiddleware<CsrfProtectionMiddleware>();

app.MapGet("/health", () => Results.Ok(new
{
    status = "Healthy",
    timestamp = DateTimeOffset.UtcNow,
    architecture = "Modular Monolith (.NET 10)",
    modules = new[] { "Identity", "Catalog", "Cart", "Order", "Inventory" }
})).AllowAnonymous();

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
