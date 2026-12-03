using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Catalog.Application.DTOs;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Domain;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using Xunit;

namespace PhoneStore.UnitTests;

public class CatalogSearchTests
{
    private static CatalogDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new CatalogDbContext(options);
    }

    [Theory]
    [InlineData("Điện thoại Samsung", "dien thoai samsung")]
    [InlineData("Máy tính xách tay", "may tinh xach tay")]
    [InlineData("  ĐỒNG   HỒ   THÔNG MINH  ", "dong ho thong minh")]
    [InlineData("Củ Sạc Nhanh Apple 20W", "cu sac nhanh apple 20w")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void SearchTextNormalizer_ShouldNormalizeVietnameseAndWhitespace(string input, string expected)
    {
        SearchTextNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public async Task CreateAndUpdateProduct_ShouldMaintainNormalizedSearchText()
    {
        using var db = CreateInMemoryDbContext();
        var cat1 = Category.Create("Điện thoại");
        var cat2 = Category.Create("Máy tính bảng");
        var brand1 = Brand.Create("Apple");
        var brand2 = Brand.Create("Samsung");
        db.Categories.AddRange(cat1, cat2);
        db.Brands.AddRange(brand1, brand2);
        await db.SaveChangesAsync();

        var service = new CatalogService(db);

        var created = await service.CreateProductAsync(new CreateProductRequest(
            cat1.Id,
            brand1.Id,
            "Điện Thoại iPhone 15 Pro",
            "Mô tả",
            "{}",
            [new CreateVariantRequest("IP15P-256-BLK", "Đen", "256GB", 28_000_000, 10)]));

        var entity = await db.Products.FindAsync(created.Value.Id);
        entity!.SearchText.Should().Be("dien thoai iphone 15 pro apple dien thoai");

        await service.UpdateProductAsync(created.Value.Id, new UpdateProductRequest(
            cat2.Id,
            brand2.Id,
            "Máy Tính Bảng Galaxy Tab S9",
            "Mô tả mới",
            "{}",
            true));

        entity = await db.Products.FindAsync(created.Value.Id);
        entity!.CategoryId.Should().Be(cat2.Id);
        entity.BrandId.Should().Be(brand2.Id);
        entity.SearchText.Should().Be("may tinh bang galaxy tab s9 samsung may tinh bang");
    }

    [Fact]
    public async Task UpdateCategoryOrBrand_ShouldSyncAffectedProductsSearchText()
    {
        using var db = CreateInMemoryDbContext();
        var cat = Category.Create("Điện thoại");
        var brand = Brand.Create("Xiaomi");
        db.Categories.Add(cat);
        db.Brands.Add(brand);
        await db.SaveChangesAsync();

        var service = new CatalogService(db);
        var created = await service.CreateProductAsync(new CreateProductRequest(
            cat.Id,
            brand.Id,
            "Xiaomi 14 Ultra",
            "Mô tả",
            "{}",
            null));

        await service.UpdateCategoryAsync(cat.Id, new UpdateCategoryRequest("Smartphone Cao Cấp", true));
        var product = await db.Products.FindAsync(created.Value.Id);
        product!.SearchText.Should().Be("xiaomi 14 ultra xiaomi smartphone cao cap");

        await service.UpdateBrandAsync(brand.Id, new UpdateBrandRequest("Xiaomi Global", true));
        product = await db.Products.FindAsync(created.Value.Id);
        product!.SearchText.Should().Be("xiaomi 14 ultra xiaomi global smartphone cao cap");
    }

    [Theory]
    [InlineData("điện thoại", "Điện Thoại iPhone 15 Pro")]
    [InlineData("dien thoai", "Điện Thoại iPhone 15 Pro")]
    [InlineData("IPHONE 15", "Điện Thoại iPhone 15 Pro")]
    [InlineData("IP15P-256", "Điện Thoại iPhone 15 Pro")]
    [InlineData("sac nhanh", "Củ Sạc Nhanh Apple 20W")]
    [InlineData("SẠC NHANH", "Củ Sạc Nhanh Apple 20W")]
    public async Task GetProducts_ShouldMatchAccentedUnaccentedCaseInsensitiveAndSku(string search, string expectedName)
    {
        using var db = CreateInMemoryDbContext();
        var catPhone = Category.Create("Điện thoại");
        var catAccessory = Category.Create("Phụ kiện");
        var brandApple = Brand.Create("Apple");
        db.Categories.AddRange(catPhone, catAccessory);
        db.Brands.Add(brandApple);
        await db.SaveChangesAsync();

        var service = new CatalogService(db);
        await service.CreateProductAsync(new CreateProductRequest(
            catPhone.Id,
            brandApple.Id,
            "Điện Thoại iPhone 15 Pro",
            "Flagship",
            "{}",
            [new CreateVariantRequest("IP15P-256", "Titan", "256GB", 28_000_000, 5)]));

        await service.CreateProductAsync(new CreateProductRequest(
            catAccessory.Id,
            brandApple.Id,
            "Củ Sạc Nhanh Apple 20W",
            "Phụ kiện",
            "{}",
            [new CreateVariantRequest("CHG-20W", "Trắng", "20W", 500_000, 20)]));

        var result = await service.GetProductsAsync(new ProductFilterQuery(search, null, null, null, null, null));

        result.Value.Items.Should().ContainSingle(p => p.Name == expectedName);
    }

    [Fact]
    public void NpgsqlSearchQuery_ShouldTranslateSearchTextAndSkuLikeToSql()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql("Host=localhost;Port=5433;Database=phonestore_db;Username=postgres;Password=postgres")
            .Options;

        using var db = new CatalogDbContext(options);
        var tokens = SearchTextNormalizer.Normalize("điện thoại").Split(' ', StringSplitOptions.RemoveEmptyEntries);

        IQueryable<Product> query = db.Products.AsNoTracking().Where(p => p.IsActive);
        foreach (var token in tokens)
        {
            var pattern = $"%{token}%";
            var skuPattern = $"%{token.ToUpperInvariant()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.SearchText, pattern, "\\")
                || p.Variants.Any(v => v.IsActive && EF.Functions.Like(v.Sku, skuPattern, "\\")));
        }

        var sql = query.ToQueryString();
        sql.Should().Contain("\"SearchText\" LIKE");
        sql.Should().Contain("\"Sku\" LIKE");
    }

    [Fact]
    public void ProductUpdateSearchText_ShouldCombineProductBrandAndCategoryUsingNormalizer()
    {
        var product = Product.Create(1, 2, "Galaxy S24", "Mô tả");
        product.SearchText.Should().Be("galaxy s24");

        product.UpdateSearchText("Samsung", "Điện thoại");
        product.SearchText.Should().Be("galaxy s24 samsung dien thoai");
    }
}
