using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Domain.Enums;

namespace PhoneStore.Modules.Order.Endpoints;

[ApiController]
[Route("api/v1/orders")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PaymentsController(PaymentService payments, IOptions<BankTransferOptions> options,
    IOptions<SePayOptions> sePayOptions) : ControllerBase
{
    [HttpGet("payment-options")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public IActionResult Options() => Ok(ApiResponse<object>.Ok(new
    {
        qrEnabled = options.Value.Enabled && options.Value.IsValid(), currency = "VND",
        confirmationMode = sePayOptions.Value.Enabled ? "SEPAY_GATEWAY" : "MANUAL"
    }));

    [HttpGet("{orderId:long}/payment")]
    [Authorize(Policy = AuthorizationPolicies.RequireAuthenticated)]
    public async Task<IActionResult> Get(long orderId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<OrderPaymentDto>.Ok(await payments.GetAsync(orderId, User, cancellationToken)));

    [HttpPost("{orderId:long}/payment/checkout")]
    [Authorize(Policy = AuthorizationPolicies.RequireCustomer)]
    public async Task<IActionResult> StartCheckout(long orderId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<SePayCheckoutDto>.Ok(await payments.CreateSePayCheckoutAsync(orderId, User, cancellationToken)));

    [HttpGet("/api/v1/admin/orders/qr-payments")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> List(PaymentStatus status = PaymentStatus.UNPAID, int page = 1, int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Ok(ApiResponse<PagedResult<OrderPaymentDto>>.Ok(await payments.ListAsync(status, page, pageSize, cancellationToken)));

    /// <summary>Nhân viên xác nhận SAU khi kiểm tra giao dịch có trên sao kê ngân hàng.</summary>
    [HttpPost("{orderId:long}/payment/confirm")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> Confirm(long orderId, ConfirmBankTransferRequest request, CancellationToken cancellationToken) =>
        Ok(ApiResponse<OrderPaymentDto>.Ok(await payments.ReconcileAsync(orderId, User, request, false, cancellationToken), "Đã đối soát và ghi nhận tiền QR."));

    /// <summary>Chỉ ghi nhận hoàn tiền đã thực hiện tại ngân hàng; API không tự chuyển tiền.</summary>
    [HttpPost("{orderId:long}/payment/refund")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> Refund(long orderId, ConfirmBankTransferRequest request, CancellationToken cancellationToken) =>
        Ok(ApiResponse<OrderPaymentDto>.Ok(await payments.ReconcileAsync(orderId, User, request, true, cancellationToken), "Đã ghi nhận khoản hoàn tiền tại ngân hàng."));
}
