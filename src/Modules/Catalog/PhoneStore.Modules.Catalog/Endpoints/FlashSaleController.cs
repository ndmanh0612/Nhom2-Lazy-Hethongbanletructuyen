using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.Modules.Catalog.Application.Services;

namespace PhoneStore.Modules.Catalog.Endpoints;

/// <summary>Flash sale theo khung giờ (giống Shopee) và quản lý sản phẩm flash sale cho nhân viên.</summary>
[ApiController]
public class FlashSaleController : ControllerBase
{
    private readonly IFlashSaleService _service;
    private readonly ICurrentUser _currentUser;

    public FlashSaleController(IFlashSaleService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    /// <summary>Khung đang diễn ra (mặc định) hoặc khung sắp tới (?slot=hour) cùng sản phẩm của khung đó.</summary>
    [HttpGet("api/v1/flash-sales")]
    [AllowAnonymous]
    public async Task<IActionResult> Get([FromQuery] int? slot, CancellationToken ct)
        => Ok(ApiResponse<FlashSaleDto>.Ok(await _service.GetAsync(slot, _currentUser.UserId, ct)));

    [HttpPut("api/v1/flash-sales/items/{itemId:long}/reminder")]
    [Authorize(Policy = AuthorizationPolicies.RequireAuthenticated)]
    public async Task<IActionResult> SetReminder(long itemId, CancellationToken ct)
    {
        await _service.SetReminderAsync(RequireUserId(), itemId, true, ct);
        return NoContent();
    }

    [HttpDelete("api/v1/flash-sales/items/{itemId:long}/reminder")]
    [Authorize(Policy = AuthorizationPolicies.RequireAuthenticated)]
    public async Task<IActionResult> RemoveReminder(long itemId, CancellationToken ct)
    {
        await _service.SetReminderAsync(RequireUserId(), itemId, false, ct);
        return NoContent();
    }

    [HttpGet("api/v1/staff/flash-sales/items")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> GetAdminItems(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FlashSaleAdminItemDto>>.Ok(await _service.GetAdminItemsAsync(ct)));

    [HttpPost("api/v1/staff/flash-sales/items")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> Create([FromBody] UpsertFlashSaleItemRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created,
            ApiResponse<FlashSaleAdminItemDto>.Ok(await _service.CreateAsync(request, ct), "Đã thêm sản phẩm flash sale."));

    [HttpPut("api/v1/staff/flash-sales/items/{itemId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> Update(long itemId, [FromBody] UpsertFlashSaleItemRequest request, CancellationToken ct)
        => Ok(ApiResponse<FlashSaleAdminItemDto>.Ok(await _service.UpdateAsync(itemId, request, ct), "Đã cập nhật."));

    [HttpDelete("api/v1/staff/flash-sales/items/{itemId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> Delete(long itemId, CancellationToken ct)
    {
        await _service.DeleteAsync(itemId, ct);
        return NoContent();
    }

    private long RequireUserId()
        => _currentUser.UserId ?? throw new UnauthorizedAccessException("Bạn cần đăng nhập.");
}
