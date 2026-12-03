using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Catalog.Application.Services;
using PhoneStore.Modules.Catalog.Domain.Entities;
using PhoneStore.Modules.Catalog.Endpoints;
using PhoneStore.Modules.Catalog.Infrastructure.Persistence;
using Xunit;

namespace PhoneStore.UnitTests;

public class EngagementServiceTests
{
    private static CatalogDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new CatalogDbContext(options);
    }

    private static async Task<long> SeedActiveProductAsync(CatalogDbContext db)
    {
        var category = Category.Create("Điện thoại");
        var brand = Brand.Create("Apple");
        db.Categories.Add(category);
        db.Brands.Add(brand);
        await db.SaveChangesAsync();

        var product = Product.Create(category.Id, brand.Id, "iPhone 15", "Mô tả");
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private sealed class FakeUserProfileContract : IUserProfileContract
    {
        private readonly Dictionary<long, UserDisplayInfo> _users = new();

        public void Register(long userId, string fullName, bool isActive = true)
            => _users[userId] = new UserDisplayInfo(userId, fullName, isActive);

        public Task<UserDisplayInfo?> GetUserDisplayInfoAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult(_users.GetValueOrDefault(userId));
    }

    [Fact]
    public void UpsertReviewRequest_ShouldNotHaveReviewerNameProperty_AndReviewDtoShouldNotExposeUserId()
    {
        typeof(UpsertReviewRequest).GetProperty("ReviewerName", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
            .Should().BeNull();

        typeof(ReviewDto).GetProperty("UserId", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
            .Should().BeNull();

        typeof(ReviewDto).GetProperty("IsMine", BindingFlags.Public | BindingFlags.Instance)
            .Should().NotBeNull();
    }

    [Fact]
    public async Task UpsertReview_ShouldUseTrustedServerDisplayName_AndIgnoreSpoofedClientReviewerName()
    {
        using var db = CreateDbContext();
        var productId = await SeedActiveProductAsync(db);

        var profiles = new FakeUserProfileContract();
        profiles.Register(10, "Nguyễn Văn Thật");

        var service = new EngagementService(db, profiles);

        // Giả lập JSON client cố tình truyền reviewerName và userId giả mạo.
        var json = """{"reviewerName":"Admin Giả Mạo","userId":999,"rating":5,"comment":"Máy rất tốt"}""";
        var request = JsonSerializer.Deserialize<UpsertReviewRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var dto = await service.UpsertReviewAsync(productId, userId: 10, request);

        dto.ReviewerName.Should().Be("Nguyễn Văn Thật");
        dto.IsMine.Should().BeTrue();
        dto.Rating.Should().Be(5);
        dto.Comment.Should().Be("Máy rất tốt");

        var serialized = JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        serialized.Should().NotContain("userId");
        serialized.Should().Contain("isMine");
    }

    [Fact]
    public async Task UpsertReview_ShouldThrowNotFound_WhenUserProfileDoesNotExist()
    {
        using var db = CreateDbContext();
        var productId = await SeedActiveProductAsync(db);
        var profiles = new FakeUserProfileContract();
        var service = new EngagementService(db, profiles);

        var act = () => service.UpsertReviewAsync(productId, userId: 404, new UpsertReviewRequest(5, "Test"));

        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Code.Should().Be("USER_NOT_FOUND");
    }

    [Fact]
    public async Task UpsertReview_ShouldThrowForbidden_WhenUserIsLocked()
    {
        using var db = CreateDbContext();
        var productId = await SeedActiveProductAsync(db);
        var profiles = new FakeUserProfileContract();
        profiles.Register(11, "Tài Khoản Bị Khóa", isActive: false);
        var service = new EngagementService(db, profiles);

        var act = () => service.UpsertReviewAsync(productId, userId: 11, new UpsertReviewRequest(4, "Ok"));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpsertReview_ShouldFallbackDisplayName_WhenProfileFullNameIsBlank()
    {
        using var db = CreateDbContext();
        var productId = await SeedActiveProductAsync(db);
        var profiles = new FakeUserProfileContract();
        profiles.Register(12, "   ");
        var service = new EngagementService(db, profiles);

        var dto = await service.UpsertReviewAsync(productId, userId: 12, new UpsertReviewRequest(4, "Tạm ổn"));

        dto.ReviewerName.Should().Be("Khách hàng");
        dto.IsMine.Should().BeTrue();
    }

    [Fact]
    public async Task GetReviews_ShouldSetIsMineAccurately_ForOwner_OtherUser_AndGuest()
    {
        using var db = CreateDbContext();
        var productId = await SeedActiveProductAsync(db);
        var profiles = new FakeUserProfileContract();
        profiles.Register(10, "Khách Một");
        profiles.Register(20, "Khách Hai");
        var service = new EngagementService(db, profiles);

        await service.UpsertReviewAsync(productId, 10, new UpsertReviewRequest(5, "Đánh giá 1"));
        await service.UpsertReviewAsync(productId, 20, new UpsertReviewRequest(3, "Đánh giá 2"));

        var forUser10 = await service.GetReviewsAsync(productId, currentUserId: 10);
        forUser10.Items.Single(i => i.ReviewerName == "Khách Một").IsMine.Should().BeTrue();
        forUser10.Items.Single(i => i.ReviewerName == "Khách Hai").IsMine.Should().BeFalse();

        var forGuest = await service.GetReviewsAsync(productId, currentUserId: null);
        forGuest.Items.Should().AllSatisfy(i => i.IsMine.Should().BeFalse());
    }

    [Fact]
    public void EngagementController_ShouldEnforceRequireCustomerAndPerUserRateLimitingOnCustomerEndpoints()
    {
        var controllerType = typeof(EngagementController);

        void AssertCustomerAndRateLimited(string methodName)
        {
            var method = controllerType.GetMethod(methodName)!;
            var authorize = method.GetCustomAttribute<AuthorizeAttribute>();
            authorize.Should().NotBeNull($"{methodName} phải có [Authorize]");
            authorize!.Policy.Should().Be(AuthorizationPolicies.RequireCustomer);

            var rateLimit = method.GetCustomAttribute<EnableRateLimitingAttribute>();
            rateLimit.Should().NotBeNull($"{methodName} phải có [EnableRateLimiting]");
            rateLimit!.PolicyName.Should().Be("per-user");
        }

        AssertCustomerAndRateLimited(nameof(EngagementController.UpsertReview));
        AssertCustomerAndRateLimited(nameof(EngagementController.DeleteReview));
        AssertCustomerAndRateLimited(nameof(EngagementController.GetWishlist));
        AssertCustomerAndRateLimited(nameof(EngagementController.AddToWishlist));
        AssertCustomerAndRateLimited(nameof(EngagementController.RemoveFromWishlist));

        var getReviews = controllerType.GetMethod(nameof(EngagementController.GetReviews))!;
        getReviews.GetCustomAttribute<AllowAnonymousAttribute>().Should().NotBeNull();
        getReviews.GetCustomAttribute<EnableRateLimitingAttribute>().Should().BeNull();
    }
}
