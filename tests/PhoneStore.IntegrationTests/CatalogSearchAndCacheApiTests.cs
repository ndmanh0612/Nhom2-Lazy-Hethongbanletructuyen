using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Npgsql;

namespace PhoneStore.IntegrationTests;

[Collection(ApiTestCollection.Name)]
public class CatalogSearchAndCacheApiTests : IAsyncLifetime
{
    private readonly PhoneStoreApiFactory _factory;
    private HttpClient _anonymousClient = null!;
    private HttpClient _staffClient = null!;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public CatalogSearchAndCacheApiTests(PhoneStoreApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _anonymousClient = _factory.CreateClient();
        _staffClient = await AuthTestHelper.CreateAuthenticatedStaffAsync(_factory);
    }

    public Task DisposeAsync()
    {
        _anonymousClient.Dispose();
        _staffClient.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Search_supports_vietnamese_accented_unaccented_case_insensitive_and_sku()
    {
        var categories = await _anonymousClient.GetFromJsonAsync<JsonElement>("/api/v1/categories", Json);
        var categoryId = categories.GetProperty("data")[0].GetProperty("id").GetInt64();
        var brands = await _anonymousClient.GetFromJsonAsync<JsonElement>("/api/v1/brands", Json);
        var brandId = brands.GetProperty("data")[0].GetProperty("id").GetInt64();

        var sku = $"TRGM-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
        var productName = $"Máy Tính Xách Tay Demo {Guid.NewGuid():N}"[..36];

        var createResponse = await _staffClient.PostAsJsonAsync("/api/v1/admin/products", new
        {
            categoryId,
            brandId,
            name = productName,
            description = "Test tìm kiếm SQL",
            specificationsJson = "{}",
            variants = new[] { new { sku, color = "Bạc", capacity = "512GB", price = 25_000_000, stockQuantity = 5 } }
        }, Json);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        // Tìm tiếng Việt có dấu, không dấu, hoa/thường và theo SKU.
        foreach (var term in new[] { "máy tính xách tay", "may tinh xach tay", "MAY TINH", sku })
        {
            var res = await _anonymousClient.GetAsync($"/api/v1/products?search={Uri.EscapeDataString(term)}&pageSize=20");
            res.StatusCode.Should().Be(HttpStatusCode.OK);
            var payload = await res.Content.ReadFromJsonAsync<JsonElement>(Json);
            var items = payload.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
            items.Should().Contain(i => i.GetProperty("name").GetString() == productName);
        }
    }

    [Fact]
    public async Task Category_and_brand_reject_case_insensitive_duplicate_names()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var catName = $"Phụ kiện {suffix}";

        (await _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name = catName }, Json))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var dupCat = await _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name = catName.ToUpperInvariant() }, Json);
        dupCat.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var brandName = $"ThươngHiệu {suffix}";
        (await _staffClient.PostAsJsonAsync("/api/v1/admin/brands", new { name = brandName }, Json))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var dupBrand = await _staffClient.PostAsJsonAsync("/api/v1/admin/brands", new { name = brandName.ToLowerInvariant() }, Json);
        dupBrand.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Output_cache_caches_public_catalog_get_and_evicts_after_admin_write()
    {
        // Warm cache
        var first = await _anonymousClient.GetAsync("/api/v1/categories");
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await _anonymousClient.GetAsync("/api/v1/categories");
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        // Admin tạo category mới -> phải evict cache tag "catalog"
        var newName = $"Danh mục Cache {Guid.NewGuid():N}"[..28];
        var create = await _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name = newName }, Json);
        create.StatusCode.Should().Be(HttpStatusCode.Created);

        var afterCreate = await _anonymousClient.GetFromJsonAsync<JsonElement>("/api/v1/categories", Json);
        afterCreate.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("name").GetString())
            .Should().Contain(newName);
    }

    [Fact]
    public async Task Patch_on_admin_categories_and_brands_is_not_supported_while_put_works()
    {
        var catName = $"CatPut {Guid.NewGuid():N}"[..20];
        var createdCat = await _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name = catName }, Json);
        var catId = (await createdCat.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("data").GetProperty("id").GetInt64();

        var patchCatRes = await _staffClient.PatchAsJsonAsync($"/api/v1/admin/categories/{catId}", new { name = $"{catName}2", isActive = true }, Json);
        patchCatRes.StatusCode.Should().BeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);

        var putCatRes = await _staffClient.PutAsJsonAsync($"/api/v1/admin/categories/{catId}", new { name = $"{catName}2", isActive = true }, Json);
        putCatRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var brandName = $"BrandPut {Guid.NewGuid():N}"[..20];
        var createdBrand = await _staffClient.PostAsJsonAsync("/api/v1/admin/brands", new { name = brandName }, Json);
        var brandId = (await createdBrand.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("data").GetProperty("id").GetInt64();

        var patchBrandRes = await _staffClient.PatchAsJsonAsync($"/api/v1/admin/brands/{brandId}", new { name = $"{brandName}2", isActive = true }, Json);
        patchBrandRes.StatusCode.Should().BeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);

        var putBrandRes = await _staffClient.PutAsJsonAsync($"/api/v1/admin/brands/{brandId}", new { name = $"{brandName}2", isActive = true }, Json);
        putBrandRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Updating_category_name_syncs_product_search_text_and_evicts_cache()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var oldCat = $"Danh mục cũ {suffix}";
        var newCat = $"Danh mục mới {suffix}";
        var brandRes = await _anonymousClient.GetFromJsonAsync<JsonElement>("/api/v1/brands", Json);
        var brandId = brandRes.GetProperty("data")[0].GetProperty("id").GetInt64();

        var catCreate = await _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name = oldCat }, Json);
        catCreate.StatusCode.Should().Be(HttpStatusCode.Created);
        var catId = (await catCreate.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("data").GetProperty("id").GetInt64();

        var prodName = $"Sản phẩm đồng bộ {suffix}";
        var skuSync = $"SYNC-{suffix}".ToUpperInvariant();
        var prodCreate = await _staffClient.PostAsJsonAsync("/api/v1/admin/products", new
        {
            categoryId = catId,
            brandId,
            name = prodName,
            description = "Test sync SearchText",
            specificationsJson = "{}",
            variants = new[]
            {
                new { sku = skuSync, color = "Đen", capacity = "128GB", price = 15_000_000, stockQuantity = 5 }
            }
        }, Json);
        prodCreate.StatusCode.Should().Be(HttpStatusCode.Created);

        // Warm cache & search theo tên danh mục mới (chưa có)
        var beforeRename = await _anonymousClient.GetFromJsonAsync<JsonElement>($"/api/v1/products?search={Uri.EscapeDataString($"danh muc moi {suffix}")}", Json);
        beforeRename.GetProperty("data").GetProperty("items").GetArrayLength().Should().Be(0);

        // Đổi tên danh mục -> phải sync SearchText & evict OutputCache
        var renameRes = await _staffClient.PutAsJsonAsync($"/api/v1/admin/categories/{catId}", new { name = newCat, isActive = true }, Json);
        renameRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var afterRename = await _anonymousClient.GetFromJsonAsync<JsonElement>($"/api/v1/products?search={Uri.EscapeDataString($"danh muc moi {suffix}")}", Json);
        afterRename.GetProperty("data").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("name").GetString())
            .Should().Contain(prodName);
    }

    [Fact]
    public async Task Postgres_has_pg_trgm_extension_backfilled_search_text_and_all_required_indexes()
    {
        var adminConn = Environment.GetEnvironmentVariable("PHONESTORE_TEST_ADMIN_CONNECTION")
            ?? "Host=localhost;Port=5433;Database=postgres;Username=postgres;Password=postgres";
        var csBuilder = new NpgsqlConnectionStringBuilder(adminConn) { Database = _factory.DatabaseName };

        await using var conn = new NpgsqlConnection(csBuilder.ConnectionString);
        await conn.OpenAsync();

        await using (var extCmd = new NpgsqlCommand("SELECT COUNT(*) FROM pg_extension WHERE extname = 'pg_trgm'", conn))
        {
            var count = Convert.ToInt64(await extCmd.ExecuteScalarAsync());
            count.Should().Be(1);
        }

        await using (var idxCmd = new NpgsqlCommand("""
            SELECT indexname, indexdef
            FROM pg_indexes
            WHERE schemaname = 'catalog'
              AND indexname IN (
                  'IX_products_SearchText_Trgm',
                  'IX_product_variants_Sku_Trgm',
                  'IX_categories_Name_Lower',
                  'IX_brands_Name_Lower'
              )
            """, conn))
        {
            var indexes = new Dictionary<string, string>(StringComparer.Ordinal);
            await using var reader = await idxCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                indexes[reader.GetString(0)] = reader.GetString(1);
            }

            indexes.Should().ContainKey("IX_products_SearchText_Trgm");
            indexes["IX_products_SearchText_Trgm"].Should().Contain("USING gin").And.Contain("gin_trgm_ops");

            indexes.Should().ContainKey("IX_product_variants_Sku_Trgm");
            indexes["IX_product_variants_Sku_Trgm"].Should().Contain("USING gin").And.Contain("gin_trgm_ops");

            indexes.Should().ContainKey("IX_categories_Name_Lower");
            indexes["IX_categories_Name_Lower"].Should().Contain("UNIQUE").And.Contain("lower");

            indexes.Should().ContainKey("IX_brands_Name_Lower");
            indexes["IX_brands_Name_Lower"].Should().Contain("UNIQUE").And.Contain("lower");
        }

        // Mọi sản phẩm seed đều phải có SearchText được điền sẵn.
        await using (var emptySearchCmd = new NpgsqlCommand("SELECT COUNT(*) FROM catalog.products WHERE coalesce(\"SearchText\", '') = ''", conn))
        {
            var emptyCount = Convert.ToInt64(await emptySearchCmd.ExecuteScalarAsync());
            emptyCount.Should().Be(0);
        }
    }

    [Fact]
    public async Task Swagger_exposes_put_only_for_category_and_brand_updates_and_includes_engagement_routes()
    {
        var swaggerResponse = await _anonymousClient.GetAsync("/swagger/v1/swagger.json");
        swaggerResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var doc = await swaggerResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        var paths = doc.GetProperty("paths");

        var categoryPath = paths.GetProperty("/api/v1/admin/categories/{categoryId}");
        categoryPath.TryGetProperty("put", out _).Should().BeTrue();
        categoryPath.TryGetProperty("patch", out _).Should().BeFalse();

        var brandPath = paths.GetProperty("/api/v1/admin/brands/{brandId}");
        brandPath.TryGetProperty("put", out _).Should().BeTrue();
        brandPath.TryGetProperty("patch", out _).Should().BeFalse();

        paths.TryGetProperty("/api/v1/products/{productId}/reviews", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/me/wishlist", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Seeded_products_have_search_text_including_product_brand_and_category()
    {
        // "Galaxy S24" có tên không chứa "Điện thoại" hay "Samsung", chỉ tìm được khi SearchText gộp đủ Product + Brand + Category.
        var res = await _anonymousClient.GetAsync("/api/v1/products?search=dien+thoai+samsung");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await res.Content.ReadFromJsonAsync<JsonElement>(Json);
        payload.GetProperty("data").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("name").GetString())
            .Should().Contain("Galaxy S24");

        var laptopRes = await _anonymousClient.GetAsync("/api/v1/products?search=laptop+dell");
        laptopRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var laptopPayload = await laptopRes.Content.ReadFromJsonAsync<JsonElement>(Json);
        laptopPayload.GetProperty("data").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("name").GetString())
            .Should().Contain("Dell XPS 15");
    }

    [Fact]
    public async Task Concurrent_case_insensitive_category_and_brand_creation_returns_409_not_500()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var catNames = new[]
        {
            $"Danh Mục Race {suffix}",
            $"danh mục race {suffix}",
            $"DANH MỤC RACE {suffix}",
            $"Danh mục Race {suffix}"
        };

        var catResponses = await Task.WhenAll(catNames.Select(name =>
            _staffClient.PostAsJsonAsync("/api/v1/admin/categories", new { name }, Json)));

        catResponses.Should().NotContain(r => r.StatusCode == HttpStatusCode.InternalServerError);
        catResponses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        catResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(catNames.Length - 1);

        foreach (var conflict in catResponses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            var err = await conflict.Content.ReadFromJsonAsync<JsonElement>(Json);
            err.GetProperty("code").GetString().Should().Be("CATEGORY_ALREADY_EXISTS");
        }

        var brandNames = new[]
        {
            $"Brand Race {suffix}",
            $"brand race {suffix}",
            $"BRAND RACE {suffix}",
            $"Brand race {suffix}"
        };

        var brandResponses = await Task.WhenAll(brandNames.Select(name =>
            _staffClient.PostAsJsonAsync("/api/v1/admin/brands", new { name }, Json)));

        brandResponses.Should().NotContain(r => r.StatusCode == HttpStatusCode.InternalServerError);
        brandResponses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        brandResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(brandNames.Length - 1);

        foreach (var conflict in brandResponses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            var err = await conflict.Content.ReadFromJsonAsync<JsonElement>(Json);
            err.GetProperty("code").GetString().Should().Be("BRAND_ALREADY_EXISTS");
        }
    }
}
