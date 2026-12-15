using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Cart.Application.DTOs;
using PhoneStore.Modules.Cart.Application.Services;

namespace PhoneStore.Modules.Cart.Endpoints;

/// <summary>
/// FR-06: Giỏ hàng của khách hàng đang đăng nhập.
/// </summary>
[ApiController]
[Route("api/v1/cart")]
// Chỉ CUSTOMER có giỏ hàng: nhân viên không tự đặt đơn / tự thu COD cho chính mình.
[Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;
    private readonly ICurrentUser _currentUser;

    public CartController(ICartService cartService, ICurrentUser currentUser)
    {
        _cartService = cartService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// FR-06: Xem giỏ hàng của khách hàng đang đăng nhập.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetCart(CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _cartService.GetCartAsync(userId, cancellationToken);
        return Ok(ApiResponse<CartDto>.Ok(result.Value));
    }

    /// <summary>
    /// FR-06: Thêm sản phẩm vào giỏ. Giá do server lấy từ Catalog, không nhận từ client.
    /// </summary>
    [HttpPost("items")]
    public async Task<IActionResult> AddItem([FromBody] AddToCartRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _cartService.AddItemAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<CartDto>.Ok(result.Value, "Đã thêm sản phẩm vào giỏ hàng."));
    }

    /// <summary>
    /// FR-06: Cập nhật số lượng của một sản phẩm trong giỏ.
    /// </summary>
    [HttpPut("items/{cartItemId:long}")]
    public async Task<IActionResult> UpdateItem(
        long cartItemId,
        [FromBody] UpdateCartItemRequest request,
        CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _cartService.UpdateItemAsync(userId, cartItemId, request, cancellationToken);
        return Ok(ApiResponse<CartDto>.Ok(result.Value, "Đã cập nhật giỏ hàng."));
    }

    /// <summary>
    /// FR-06: Xóa một sản phẩm khỏi giỏ.
    /// </summary>
    [HttpDelete("items/{cartItemId:long}")]
    public async Task<IActionResult> RemoveItem(long cartItemId, CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _cartService.RemoveItemAsync(userId, cartItemId, cancellationToken);
        return Ok(ApiResponse<CartDto>.Ok(result.Value, "Đã xóa sản phẩm khỏi giỏ hàng."));
    }

    [HttpPost("merge-guest")]
    public async Task<IActionResult> MergeGuest([FromServices] IDataProtectionProvider protection, CancellationToken ct)
    {
        var guest = new GuestCartCookie(HttpContext, protection);
        var key = guest.Read();
        if (key is null)
            return Ok(ApiResponse<IReadOnlyList<string>>.Ok([]));

        var notices = await _cartService.MergeGuestAsync(RequireUserId(), key, ct);
        guest.Delete();
        return Ok(ApiResponse<IReadOnlyList<string>>.Ok(notices));
    }

    private long RequireUserId()
    {
        return _currentUser.UserId
            ?? throw new UnauthorizedException("Vui lòng đăng nhập để sử dụng giỏ hàng.");
    }
}
