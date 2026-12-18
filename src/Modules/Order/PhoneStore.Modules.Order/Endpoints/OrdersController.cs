using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Services;

namespace PhoneStore.Modules.Order.Endpoints;

/// <summary>
/// FR-07 / FR-08 / FR-09: Nghiệp vụ đặt hàng của khách hàng.
/// FR-10 / FR-11: Nghiệp vụ xác nhận, giao hàng và thu COD của nhân viên.
///
/// Phân quyền:
/// - Đặt hàng, xem danh sách đơn của mình, hủy đơn: chỉ CUSTOMER (RequireCustomer) —
///   nhân viên không tự đặt đơn / tự thu COD cho chính mình.
/// - Xem chi tiết đơn: khách (chỉ đơn của mình) hoặc nhân viên; quyết định bởi
///   <see cref="Application.Authorization.OrderAccessHandler"/>.
/// - Xác nhận / giao / thu COD: STAFF hoặc ADMIN.
/// </summary>
[ApiController]
[Route("api/v1/orders")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly ICurrentUser _currentUser;
    private readonly ICouponService _couponService;

    public OrdersController(IOrderService orderService, ICurrentUser currentUser, ICouponService couponService)
    {
        _orderService = orderService;
        _currentUser = currentUser;
        _couponService = couponService;
    }

    /// <summary>
    /// FR-08: Danh sách đơn hàng của khách hàng đang đăng nhập.
    /// Hỗ trợ lọc theo trạng thái, khoảng thời gian tạo đơn và phân trang.
    /// </summary>
    /// <param name="query">Bộ lọc và tham số phân trang: status, fromDate, toDate, page, pageSize.</param>
    /// <param name="cancellationToken">Token hủy thao tác.</param>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public async Task<IActionResult> GetOrders(
        [FromQuery] OrderFilterQuery query,
        CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _orderService.GetOrdersAsync(userId, query, cancellationToken);
        return Ok(ApiResponse<PagedResult<OrderDto>>.Ok(result.Value));
    }

    /// <summary>
    /// FR-08: Chi tiết một đơn hàng. Khách chỉ xem được đơn của mình (đơn của người
    /// khác trả 404 để không lộ việc đơn tồn tại); nhân viên xem được mọi đơn.
    /// </summary>
    [HttpGet("{orderId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireAuthenticated)]
    public async Task<IActionResult> GetOrder(long orderId, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetOrderAsync(orderId, User, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value));
    }

    [HttpPost("coupons/preview")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public async Task<IActionResult> PreviewCoupon([FromBody] PreviewCouponRequest request, CancellationToken cancellationToken)
    {
        var result = await _couponService.PreviewAsync(request, cancellationToken);
        return Ok(ApiResponse<CouponPreviewDto>.Ok(result.Value));
    }

    /// <summary>
    /// FR-07: Checkout COD — chuyển giỏ hàng thành đơn hàng.
    /// </summary>
    [HttpPost("checkout")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var result = await _orderService.CheckoutAsync(userId, request, cancellationToken);
        return StatusCode(201, ApiResponse<OrderDto>.Ok(result.Value, "Đặt hàng thành công."));
    }

    /// <summary>
    /// FR-09: Hủy đơn hàng — phát event hoàn trả tồn kho.
    /// </summary>
    [HttpPost("{orderId:long}/cancel")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public async Task<IActionResult> CancelOrder(
        long orderId,
        [FromBody] CancelOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.CancelOrderAsync(orderId, User, request, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value, "Đã hủy đơn hàng."));
    }

    // -----------------------------------------------------------------------
    // FR-10 (N2LHTBLTT-27) / FR-11 (N2LHTBLTT-28): nghiệp vụ nhân viên.
    // Id nhân viên thao tác được lưu vào lịch sử trạng thái (ChangedBy).
    // -----------------------------------------------------------------------

    /// <summary>
    /// FR-10: Xác nhận đơn hàng (PENDING → CONFIRMED).
    /// </summary>
    [HttpPost("{orderId:long}/confirm")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> ConfirmOrder(
        long orderId,
        [FromBody] ConfirmOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.ConfirmOrderAsync(orderId, RequireUserId(), request, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value, "Đã xác nhận đơn hàng."));
    }

    /// <summary>
    /// FR-10: Bàn giao vận chuyển (CONFIRMED → SHIPPING).
    /// </summary>
    [HttpPost("{orderId:long}/ship")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> ShipOrder(
        long orderId,
        [FromBody] ShipOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.ShipOrderAsync(orderId, RequireUserId(), request, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value, "Đã bàn giao đơn hàng cho vận chuyển."));
    }

    /// <summary>
    /// FR-11: Giao hàng thành công và thu tiền COD (SHIPPING → DELIVERED).
    /// </summary>
    [HttpPost("{orderId:long}/deliver")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> DeliverOrder(
        long orderId,
        [FromBody] DeliverOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.DeliverOrderAsync(orderId, RequireUserId(), request, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value, "Đã ghi nhận giao hàng thành công."));
    }

    /// <summary>
    /// FR-11: Giao hàng thất bại — giao lại hoặc huỷ đơn (hoàn tồn kho nếu huỷ).
    /// </summary>
    [HttpPost("{orderId:long}/delivery-failed")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> FailDelivery(
        long orderId,
        [FromBody] DeliveryFailedRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.FailDeliveryAsync(orderId, RequireUserId(), request, cancellationToken);
        return Ok(ApiResponse<OrderDetailDto>.Ok(result.Value, "Đã ghi nhận giao hàng thất bại."));
    }

    /// <summary>
    /// FR-11: Danh sách đơn hàng đã giao thành công và đã thu tiền COD.
    /// </summary>
    [HttpGet("/api/v1/admin/orders/cod-collections")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> GetCodCollections(
        [FromQuery] OrderFilterQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.GetCodCollectionsAsync(query, cancellationToken);
        return Ok(ApiResponse<PagedResult<CodCollectionDto>>.Ok(result.Value));
    }

    [HttpGet("/api/v1/admin/orders/cod-orders")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> GetCodOrders([FromQuery] OrderFilterQuery query, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetCodOrdersAsync(query, cancellationToken);
        return Ok(ApiResponse<PagedResult<OrderDto>>.Ok(result.Value));
    }

    private long RequireUserId()
    {
        return _currentUser.UserId
            ?? throw new UnauthorizedException("Vui lòng đăng nhập để sử dụng chức năng này.");
    }
}
