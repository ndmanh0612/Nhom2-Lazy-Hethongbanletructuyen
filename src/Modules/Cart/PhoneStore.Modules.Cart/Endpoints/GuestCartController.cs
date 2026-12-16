using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.BuildingBlocks.Infrastructure.Web;
using PhoneStore.Modules.Cart.Application.DTOs;
using PhoneStore.Modules.Cart.Application.Services;

namespace PhoneStore.Modules.Cart.Endpoints;

[ApiController]
[AllowAnonymous]
[Route("api/v1/cart/guest")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GuestCartController(ICartService service, IDataProtectionProvider protection) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var cookie = new GuestCartCookie(HttpContext, protection);
        var key = cookie.Read() ?? cookie.Create();
        CsrfTokenProvider.GetOrCreate(HttpContext);
        CartDto cart;
        try
        {
            cart = (await service.GetCartAsync(CartOwner.Guest(key), ct)).Value;
        }
        catch (ConflictException exception) when (exception.Code == "GUEST_CART_MERGED")
        {
            // A replayed consumed cookie must start a new isolated cart.
            key = cookie.Create();
            cart = (await service.GetCartAsync(CartOwner.Guest(key), ct)).Value;
        }
        return Ok(ApiResponse<CartDto>.Ok(cart));
    }

    [HttpPost("items")]
    public async Task<IActionResult> Add(AddToCartRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CartDto>.Ok((await service.AddItemAsync(RequireGuest(), request, ct)).Value));

    [HttpPut("items/{itemId:long}")]
    public async Task<IActionResult> Update(long itemId, UpdateCartItemRequest request, CancellationToken ct) =>
        Ok(ApiResponse<CartDto>.Ok((await service.UpdateItemAsync(RequireGuest(), itemId, request, ct)).Value));

    [HttpDelete("items/{itemId:long}")]
    public async Task<IActionResult> Remove(long itemId, CancellationToken ct) =>
        Ok(ApiResponse<CartDto>.Ok((await service.RemoveItemAsync(RequireGuest(), itemId, ct)).Value));

    private CartOwner RequireGuest()
    {
        var key = new GuestCartCookie(HttpContext, protection).Read();
        if (key is null)
            throw new ValidationException("cart", "Phiên giỏ khách đã hết hạn. Vui lòng tải lại giỏ hàng.");

        return CartOwner.Guest(key);
    }
}
