using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Services;

namespace PhoneStore.Modules.Order.Endpoints;

[ApiController]
[Route("api/v1/admin/coupons")]
[Authorize(Policy = AuthorizationPolicies.RequireAdmin)]
public class AdminCouponsController(ICouponService couponService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await couponService.GetAllAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CouponDto>>.Ok(result.Value));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCouponRequest request, CancellationToken cancellationToken)
    {
        var result = await couponService.CreateAsync(request, cancellationToken);
        return StatusCode(201, ApiResponse<CouponDto>.Ok(result.Value, "Tạo mã giảm giá thành công."));
    }

    [HttpPatch("{couponId:long}/toggle")]
    public async Task<IActionResult> Toggle(long couponId, CancellationToken cancellationToken)
    {
        var result = await couponService.ToggleAsync(couponId, cancellationToken);
        return Ok(ApiResponse<CouponDto>.Ok(result.Value, "Đã cập nhật trạng thái mã giảm giá."));
    }
}
