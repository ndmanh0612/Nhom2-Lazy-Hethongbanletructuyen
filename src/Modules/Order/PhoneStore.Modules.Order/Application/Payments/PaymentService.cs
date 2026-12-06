using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Order.Application.Authorization;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Domain.Enums;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Application.Payments;

public sealed class PaymentService(OrderDbContext database, ICheckoutTransaction transaction, IAuthorizationService authorization)
{
    public async Task<OrderPaymentDto> GetAsync(long orderId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var order = await database.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        if (order is null || !(await authorization.AuthorizeAsync(user,
            new OrderAccessResource(order.Id, order.CustomerId), OrderOperations.View)).Succeeded)
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        var receipts = await ReceiptsAsync(orderId, cancellationToken);
        return ToDto(order, receipts, includeQr: true);
    }

    public async Task<PagedResult<OrderPaymentDto>> ListAsync(PaymentStatus status, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(status)) throw new ValidationException("status", "Trạng thái thanh toán không hợp lệ.");
        page = Math.Clamp(page, 1, 1_000_000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = database.Orders.AsNoTracking().Where(x => x.PaymentMethod == "QR" && x.PaymentStatus == status);
        if (status == PaymentStatus.UNPAID) query = query.Where(x => x.Status != OrderStatus.CANCELLED);
        var total = await query.LongCountAsync(cancellationToken);
        var orders = await query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return PagedResult<OrderPaymentDto>.Create(orders.Select(x => ToDto(x, [], false)).ToList(), page, pageSize, total);
    }

    public async Task<OrderPaymentDto> ReconcileAsync(long orderId, ClaimsPrincipal user,
        ConfirmBankTransferRequest request, bool refund, CancellationToken cancellationToken)
    {
        var actorId = OrderAccessHandler.GetUserId(user);
        if (user.Identity?.IsAuthenticated != true || actorId is null
            || !(user.IsInRole(AppRoles.Staff) || user.IsInRole(AppRoles.Admin)))
            throw new ForbiddenException("Chỉ nhân viên hoặc quản trị viên được đối soát chuyển khoản.");
        var bankId = (request.BankTransactionId ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(bankId, "^[A-Z0-9][A-Z0-9./_-]{3,99}$"))
            throw new ValidationException("bankTransactionId", "Nhập mã giao dịch ngân hàng từ 4–100 ký tự (chữ, số, dấu . / _ -).");
        if (request.Amount <= 0) throw new ValidationException("amount", "Số tiền phải lớn hơn 0.");
        var kind = refund ? "REFUND" : "PAYMENT";
        try
        {
            return await transaction.ExecuteAsync(async () =>
            {
                var rows = await database.Orders.FromSqlInterpolated(
                    $"SELECT *, xmin FROM ordering.orders WHERE \"Id\" = {orderId} FOR UPDATE").ToListAsync(cancellationToken);
                var order = rows.SingleOrDefault() ?? throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
                if (order.CustomerId == actorId)
                    throw new ForbiddenException("Không được tự đối soát đơn hàng của chính mình.");
                var existing = await database.BankTransferReceipts.SingleOrDefaultAsync(x => x.BankTransactionId == bankId, cancellationToken);
                if (existing is not null)
                {
                    if (existing.OrderId != orderId || existing.Kind != kind || existing.Amount != request.Amount)
                        throw new ConflictException("Mã giao dịch đã được dùng cho một đối soát khác.", "BANK_TRANSACTION_USED");
                    // Idempotent retry: preserve the current state, including any later refund/cancellation.
                    return ToDto(order, await ReceiptsAsync(orderId, cancellationToken), false);
                }
                if (refund) order.ConfirmBankRefund(request.Amount);
                else order.ConfirmBankTransfer(request.Amount);
                database.BankTransferReceipts.Add(BankTransferReceipt.Create(orderId, kind, bankId, request.Amount, actorId.Value));
                await database.SaveChangesAsync(cancellationToken);
                return ToDto(order, await ReceiptsAsync(orderId, cancellationToken), false);
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("Giao dịch hoặc khoản thanh toán này đã được đối soát. Vui lòng tải lại.", "PAYMENT_ALREADY_RECONCILED");
        }
    }

    private Task<List<PaymentReceiptDto>> ReceiptsAsync(long orderId, CancellationToken token) => database.BankTransferReceipts
        .AsNoTracking().Where(x => x.OrderId == orderId).OrderBy(x => x.ConfirmedAt)
        .Select(x => new PaymentReceiptDto(x.Kind, x.BankTransactionId, x.Amount, x.ConfirmedBy, x.ConfirmedAt)).ToListAsync(token);

    private static OrderPaymentDto ToDto(OrderEntity order, IReadOnlyList<PaymentReceiptDto> receipts, bool includeQr)
    {
        var canPay = order.PaymentMethod == "QR" && order.PaymentStatus == PaymentStatus.UNPAID && order.Status == OrderStatus.PENDING;
        var qr = includeQr && canPay ? VietQrGenerator.CreatePngDataUrl(order.BankBin!, order.BankAccountNumber!,
            order.TotalAmount, order.TransferReference!) : null;
        return new(order.Id, order.OrderNumber, order.Status.ToString(), order.PaymentMethod, order.PaymentStatus.ToString(),
            order.TotalAmount, order.CollectedAmount, order.CollectedAt, order.TransferReference, order.BankName, order.BankBin,
            order.BankAccountNumber, order.BankAccountName, qr, receipts);
    }
}
