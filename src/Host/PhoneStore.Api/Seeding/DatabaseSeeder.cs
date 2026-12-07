using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using PhoneStore.Modules.Identity.Domain.Entities;
using PhoneStore.Modules.Identity.Infrastructure.Persistence;
using PhoneStore.Modules.Identity.Infrastructure.Services;
using PhoneStore.Modules.Inventory.Domain.Entities;
using PhoneStore.Modules.Inventory.Infrastructure.Persistence;

namespace PhoneStore.Api.Seeding;

/// <summary>
/// N2LHTBLTT-40: Seed dữ liệu tối thiểu để chạy thử end-to-end local.
/// Idempotent — chạy lại nhiều lần không tạo trùng dữ liệu.
/// </summary>
public static class DatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        await SeedIdentityAsync(provider, cancellationToken);
        await SeedCatalogAsync(provider, cancellationToken);
        await SeedInventoryAsync(provider, cancellationToken);
    }

    private static async Task SeedIdentityAsync(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var dbContext = provider.GetRequiredService<IdentityDbContext>();
        var passwordHasher = provider.GetRequiredService<IPasswordHasher>();

        if (await dbContext.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        dbContext.Users.AddRange(
            User.CreateCustomer("customer@phonestore.vn", passwordHasher.HashPassword("Customer@123"), "Nguyễn Văn Khách", "0912345678"),
            User.CreateStaff("staff@phonestore.vn", passwordHasher.HashPassword("Staff@123"), "Trần Nhân Viên", "0912345679"),
            User.CreateCustomer("demo@phonestore.vn", passwordHasher.HashPassword("Demo@123"), "Tài Khoản Demo", "0900000000"),
            User.CreateWithRole("admin@phonestore.vn", passwordHasher.HashPassword("Admin@123"), "Quản Trị Hệ Thống", UserRole.ADMIN, "0900000001"));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedCatalogAsync(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var dbContext = provider.GetRequiredService<CatalogDbContext>();

        if (await dbContext.Products.AnyAsync(cancellationToken))
        {
            await BackfillEmptySeedSpecificationsAsync(dbContext, cancellationToken);
            return;
        }

        var phoneCategory = Category.Create("Điện thoại");
        var laptopCategory = Category.Create("Laptop");
        var brandApple = Brand.Create("Apple");
        var brandSamsung = Brand.Create("Samsung");
        var brandDell = Brand.Create("Dell");

        dbContext.Categories.AddRange(phoneCategory, laptopCategory);
        dbContext.Brands.AddRange(brandApple, brandSamsung, brandDell);
        await dbContext.SaveChangesAsync(cancellationToken);

        var iphone15 = Product.Create(
            phoneCategory.Id,
            brandApple.Id,
            "iPhone 15",
            "Smartphone flagship của Apple.",
            SeedSpecificationsByProductName["iPhone 15"]);
        var galaxyS24 = Product.Create(
            phoneCategory.Id,
            brandSamsung.Id,
            "Galaxy S24",
            "Smartphone cao cấp của Samsung.",
            SeedSpecificationsByProductName["Galaxy S24"]);
        var dellXps = Product.Create(
            laptopCategory.Id,
            brandDell.Id,
            "Dell XPS 15",
            "Laptop cao cấp cho dân văn phòng.",
            SeedSpecificationsByProductName["Dell XPS 15"]);

        dbContext.Products.AddRange(iphone15, galaxyS24, dellXps);
        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.ProductVariants.AddRange(
            ProductVariant.Create(iphone15.Id, "IP15-128-BLK", "Đen", "128GB", 22_900_000, 50),
            ProductVariant.Create(iphone15.Id, "IP15-256-BLU", "Xanh dương", "256GB", 25_900_000, 30),
            ProductVariant.Create(galaxyS24.Id, "GS24-256-GRY", "Xám", "256GB", 23_500_000, 40),
            ProductVariant.Create(dellXps.Id, "XPS15-512-SLV", "Bạc", "512GB", 42_900_000, 15));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedInventoryAsync(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var dbContext = provider.GetRequiredService<InventoryDbContext>();
        var catalogDbContext = provider.GetRequiredService<CatalogDbContext>();

        var variantIds = await catalogDbContext.ProductVariants
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);

        var existingVariantIds = await dbContext.ProductStocks
            .Select(stock => stock.ProductVariantId)
            .ToListAsync(cancellationToken);

        var missing = variantIds
            .Where(id => !existingVariantIds.Contains(id))
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        // N2LHTBLTT-21: mức tồn kho khởi tạo. Đặt cao để các luồng đặt hàng
        // thử nghiệm (seed dùng chung cho nhiều test class) không bị cạn tồn.
        dbContext.ProductStocks.AddRange(missing.Select(id => ProductStock.Create(id, SeedStockQuantity)));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task BackfillEmptySeedSpecificationsAsync(CatalogDbContext dbContext, CancellationToken cancellationToken)
    {
        var seedNames = SeedSpecificationsByProductName.Keys.ToArray();
        var products = await dbContext.Products
            .Where(product => seedNames.Contains(product.Name))
            .ToListAsync(cancellationToken);

        var hasChanges = false;
        foreach (var product in products)
        {
            if (IsEmptySpecificationsJson(product.SpecificationsJson) &&
                SeedSpecificationsByProductName.TryGetValue(product.Name, out var defaultSpecs))
            {
                product.UpdateInfo(product.Name, product.Description, defaultSpecs, product.IsActive);
                hasChanges = true;
            }
        }

        if (hasChanges)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static bool IsEmptySpecificationsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind switch
            {
                JsonValueKind.Null => true,
                JsonValueKind.Object => !document.RootElement.EnumerateObject().MoveNext(),
                JsonValueKind.Array => document.RootElement.GetArrayLength() == 0,
                _ => false
            };
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static readonly JsonSerializerOptions SpecJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly IReadOnlyDictionary<string, string> SeedSpecificationsByProductName =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iPhone 15"] = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["Màn hình"] = "6.1\" Super Retina XDR OLED",
                ["Chip"] = "Apple A16 Bionic",
                ["RAM"] = "6 GB",
                ["Bộ nhớ"] = "128 GB / 256 GB",
                ["Camera"] = "Chính 48 MP & Phụ 12 MP",
                ["Pin"] = "3.349 mAh",
                ["Hệ điều hành"] = "iOS 17",
                ["Cổng kết nối"] = "USB-C"
            }, SpecJsonOptions),
            ["Galaxy S24"] = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["Màn hình"] = "6.2\" Dynamic AMOLED 2X, 120Hz",
                ["Chip"] = "Exynos 2400",
                ["RAM"] = "8 GB",
                ["Bộ nhớ"] = "256 GB",
                ["Camera"] = "50 MP + 12 MP + 10 MP",
                ["Pin"] = "4.000 mAh",
                ["Hệ điều hành"] = "Android 14",
                ["Tính năng AI"] = "Galaxy AI"
            }, SpecJsonOptions),
            ["Dell XPS 15"] = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["Màn hình"] = "15.6\" OLED 3.5K",
                ["Chip"] = "Intel Core i7-13700H",
                ["RAM"] = "16 GB DDR5",
                ["Bộ nhớ"] = "512 GB SSD NVMe",
                ["Pin"] = "86 Wh",
                ["Hệ điều hành"] = "Windows 11 Home",
                ["Trọng lượng"] = "1,86 kg"
            }, SpecJsonOptions)
        };

    /// <summary>
    /// Số lượng tồn khởi tạo cho mỗi phiên bản sản phẩm.
    /// </summary>
    private const int SeedStockQuantity = 10_000;
}
