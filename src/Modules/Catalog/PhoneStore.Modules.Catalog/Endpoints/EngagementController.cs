using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Catalog.Application.Services;

namespace PhoneStore.Modules.Catalog.Endpoints;

/// <summary>
/// Đánh giá sản phẩm và danh sách yêu thích của khách hàng.
/// </summary>
[ApiController]
public class EngagementController : ControllerBase
{
    private readonly IEngagementService _service;
    private readonly ICurrentUser _currentUser;

    public EngagementController(IEngagementService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Danh sách đánh giá công khai của một sản phẩm.
    /// </summary>
    [HttpGet("api/v1/products/{productId:long}/reviews")]
    [AllowAnonymous]
    public async Task<IActionResult> GetReviews(long productId, CancellationToken ct)
    {
        var summary = await _service.GetReviewsAsync(productId, _currentUser.UserId, ct);
        return Ok(ApiResponse<ReviewSummaryDto>.Ok(summary));
    }

    /// <summary>
    /// Khách hàng tạo hoặc cập nhật đánh giá của chính mình cho sản phẩm.
    /// </summary>
    [HttpPut("api/v1/products/{productId:long}/reviews")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    [EnableRateLimiting("per-user")]
    public async Task<IActionResult> UpsertReview(
        long productId,
        [FromBody] UpsertReviewRequest request,
        CancellationToken ct)
    {
        var dto = await _service.UpsertReviewAsync(productId, RequireUserId(), request, ct);
        return Ok(ApiResponse<ReviewDto>.Ok(dto, "Đã lưu đánh giá."));
    }

    /// <summary>
    /// Khách hàng xóa đánh giá của chính mình.
    /// </summary>
    [HttpDelete("api/v1/products/{productId:long}/reviews")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    [EnableRateLimiting("per-user")]
    public async Task<IActionResult> DeleteReview(long productId, CancellationToken ct)
    {
        await _service.DeleteReviewAsync(productId, RequireUserId(), ct);
        return NoContent();
    }

    /// <summary>
    /// Lấy danh sách sản phẩm yêu thích của khách hàng.
    /// </summary>
    [HttpGet("api/v1/me/wishlist")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    [EnableRateLimiting("per-user")]
    public async Task<IActionResult> GetWishlist(CancellationToken ct)
    {
        var items = await _service.GetWishlistAsync(RequireUserId(), ct);
        return Ok(ApiResponse<IReadOnlyList<long>>.Ok(items));
    }

    /// <summary>
    /// Thêm sản phẩm vào danh sách yêu thích.
    /// </summary>
    [HttpPut("api/v1/me/wishlist/{productId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    [EnableRateLimiting("per-user")]
    public async Task<IActionResult> AddToWishlist(long productId, CancellationToken ct)
    {
        await _service.AddToWishlistAsync(RequireUserId(), productId, ct);
        return NoContent();
    }

    /// <summary>
    /// Xóa sản phẩm khỏi danh sách yêu thích.
    /// </summary>
    [HttpDelete("api/v1/me/wishlist/{productId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    [EnableRateLimiting("per-user")]
    public async Task<IActionResult> RemoveFromWishlist(long productId, CancellationToken ct)
    {
        await _service.RemoveFromWishlistAsync(RequireUserId(), productId, ct);
        return NoContent();
    }

    private long RequireUserId()
    {
        return _currentUser.UserId
            ?? throw new UnauthorizedException("Vui lòng đăng nhập để sử dụng chức năng này.");
    }
}
