using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Catalog.Application.DTOs;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Endpoints;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using Xunit;

namespace PhoneStore.UnitTests;

public class CatalogOutputCacheAndRoutingTests
{
    private sealed class FakeOutputCacheStore : IOutputCacheStore
    {
        public List<string> EvictedTags { get; } = [];

        public ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken)
        {
            EvictedTags.Add(tag);
            return ValueTask.CompletedTask;
        }

        public ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
            => ValueTask.FromResult<byte[]?>(null);

        public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
    }

    private static CatalogDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new CatalogDbContext(options);
    }

    [Fact]
    public void PublicCatalogGets_ShouldHaveCatalogOutputCache_AndPersonalizedGetsShouldNot()
    {
        static void AssertHasCatalogCache(Type controller, string methodName)
        {
            var attr = controller.GetMethod(methodName)!.GetCustomAttribute<OutputCacheAttribute>();
            attr.Should().NotBeNull($"{controller.Name}.{methodName} phải có [OutputCache]");
            attr!.PolicyName.Should().Be("catalog");
        }

        AssertHasCatalogCache(typeof(CategoriesController), nameof(CategoriesController.GetCategories));
        AssertHasCatalogCache(typeof(CategoriesController), nameof(CategoriesController.GetCategoryById));
        AssertHasCatalogCache(typeof(BrandsController), nameof(BrandsController.GetBrands));
        AssertHasCatalogCache(typeof(BrandsController), nameof(BrandsController.GetBrandById));
        AssertHasCatalogCache(typeof(ProductsController), nameof(ProductsController.GetProducts));
        AssertHasCatalogCache(typeof(ProductsController), nameof(ProductsController.GetProductById));

        typeof(EngagementController).GetMethod(nameof(EngagementController.GetReviews))!
            .GetCustomAttribute<OutputCacheAttribute>().Should().BeNull();
        typeof(EngagementController).GetMethod(nameof(EngagementController.GetWishlist))!
            .GetCustomAttribute<OutputCacheAttribute>().Should().BeNull();
        typeof(ProductsController).GetMethod(nameof(ProductsController.GetPresignedUrl))!
            .GetCustomAttribute<OutputCacheAttribute>().Should().BeNull();
    }

    [Fact]
    public void UpdateCategoryAndBrand_ShouldUsePutOnly_WithoutPatch()
    {
        var updateCategory = typeof(CategoriesController).GetMethod(nameof(CategoriesController.UpdateCategory))!;
        updateCategory.GetCustomAttributes<HttpPutAttribute>().Should().ContainSingle();
        updateCategory.GetCustomAttributes<HttpPatchAttribute>().Should().BeEmpty();

        var updateBrand = typeof(BrandsController).GetMethod(nameof(BrandsController.UpdateBrand))!;
        updateBrand.GetCustomAttributes<HttpPutAttribute>().Should().ContainSingle();
        updateBrand.GetCustomAttributes<HttpPatchAttribute>().Should().BeEmpty();
    }

    [Fact]
    public async Task AdminWriteOperations_ShouldEvictCatalogCacheAfterSuccessfulSave_AndNotOnFailure()
    {
        using var db = CreateDbContext();
        var cache = new FakeOutputCacheStore();
        var service = new CatalogService(db, outputCacheStore: cache);

        // Create Category -> evict
        var cat = await service.CreateCategoryAsync(new CreateCategoryRequest("Điện thoại"));
        cache.EvictedTags.Should().HaveCount(1);
        cache.EvictedTags.Last().Should().Be("catalog");

        // Duplicate Category -> ConflictException -> không evict thêm
        await Assert.ThrowsAsync<ConflictException>(() => service.CreateCategoryAsync(new CreateCategoryRequest("điện thoại")));
        cache.EvictedTags.Should().HaveCount(1);

        // Update Category -> evict
        await service.UpdateCategoryAsync(cat.Value.Id, new UpdateCategoryRequest("Điện thoại thông minh", true));
        cache.EvictedTags.Should().HaveCount(2);

        // Create Brand -> evict
        var brand = await service.CreateBrandAsync(new CreateBrandRequest("Apple"));
        cache.EvictedTags.Should().HaveCount(3);

        // Create Product -> evict
        var prod = await service.CreateProductAsync(new CreateProductRequest(
            cat.Value.Id,
            brand.Value.Id,
            "iPhone 15",
            "Mô tả",
            "{}",
            [new CreateVariantRequest("IP15-128", "Đen", "128GB", 20_000_000, 10)]));
        cache.EvictedTags.Should().HaveCount(4);

        // Update Product -> evict
        await service.UpdateProductAsync(prod.Value.Id, new UpdateProductRequest(cat.Value.Id, brand.Value.Id, "iPhone 15 Pro", "Mô tả", "{}", true));
        cache.EvictedTags.Should().HaveCount(5);

        // Update Variant -> evict
        await service.UpdateVariantAsync(prod.Value.Variants[0].Id, new UpdateVariantRequest("IP15-128", "Đen", "128GB", 21_000_000, true));
        cache.EvictedTags.Should().HaveCount(6);

        // Delete Product -> evict
        await service.DeleteProductAsync(prod.Value.Id);
        cache.EvictedTags.Should().HaveCount(7);
        cache.EvictedTags.Should().AllBe("catalog");
    }
}
