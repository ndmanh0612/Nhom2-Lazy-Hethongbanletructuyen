using System.Security.Claims;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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

public sealed class PaymentService(OrderDbContext database, ICheckoutTransaction transaction, IAuthorizationService authorization,
    IOptions<BankTransferOptions> bankOptions, IOptions<SePayOptions> sePayOptions, ILogger<PaymentService> logger)
{
    private const long SystemActorId = 0;
    public async Task<OrderPaymentDto> GetAsync(long orderId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var order = await database.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        if (order is null || !(await authorization.AuthorizeAsync(user,
            new OrderAccessResource(order.Id, order.CustomerId), OrderOperations.View)).Succeeded)
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        var receipts = await ReceiptsAsync(orderId, cancellationToken);
        return ToDto(order, receipts, includeQr: true, ConfirmationMode());
    }

    public async Task<SePayCheckoutDto> CreateSePayCheckoutAsync(long orderId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var order = await database.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        if (order is null || !(await authorization.AuthorizeAsync(user,
            new OrderAccessResource(order.Id, order.CustomerId), OrderOperations.View)).Succeeded)
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        if (!user.IsInRole(AppRoles.Customer) || OrderAccessHandler.GetUserId(user) != order.CustomerId)
            throw new ForbiddenException("Chỉ chủ đơn hàng được khởi tạo thanh toán.");
        if (!sePayOptions.Value.Enabled || !bankOptions.Value.Enabled)
            throw new ConflictException("Cổng thanh toán SePay chưa được cấu hình.", "SEPAY_UNAVAILABLE");
        if (order.PaymentMethod != "QR" || order.PaymentStatus != PaymentStatus.UNPAID || order.Status != OrderStatus.PENDING)
            throw new ConflictException("Đơn hàng không còn chờ thanh toán.", "INVALID_PAYMENT_STATUS");

        var origin = sePayOptions.Value.PublicOrigin.TrimEnd('/');
        var resultUrl = $"{origin}/#/don-hang/{order.Id}";
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["order_amount"] = order.TotalAmount.ToString(CultureInfo.InvariantCulture),
            ["merchant"] = sePayOptions.Value.MerchantId,
            ["currency"] = "VND",
            ["operation"] = "PURCHASE",
            ["order_description"] = $"PhoneStore order {order.OrderNumber}",
            ["order_invoice_number"] = order.TransferReference!,
            ["customer_id"] = order.CustomerId.ToString(CultureInfo.InvariantCulture),
            ["payment_method"] = "BANK_TRANSFER",
            ["success_url"] = resultUrl + "?payment=success",
            ["error_url"] = resultUrl + "?payment=error",
            ["cancel_url"] = resultUrl + "?payment=cancel",
            ["lang"] = "vi"
        };
        fields["signature"] = SignCheckoutFields(fields, sePayOptions.Value.MerchantSecretKey);
        return new SePayCheckoutDto(sePayOptions.Value.CheckoutUrl, fields);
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
        return PagedResult<OrderPaymentDto>.Create(orders.Select(x => ToDto(x, [], false, ConfirmationMode())).ToList(), page, pageSize, total);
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
                    return ToDto(order, await ReceiptsAsync(orderId, cancellationToken), false, ConfirmationMode());
                }
                if (refund) order.ConfirmBankRefund(request.Amount);
                else order.ConfirmBankTransfer(request.Amount);
                database.BankTransferReceipts.Add(BankTransferReceipt.Create(orderId, kind, bankId, request.Amount, actorId.Value));
                await database.SaveChangesAsync(cancellationToken);
                return ToDto(order, await ReceiptsAsync(orderId, cancellationToken), false, ConfirmationMode());
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("Giao dịch hoặc khoản thanh toán này đã được đối soát. Vui lòng tải lại.", "PAYMENT_ALREADY_RECONCILED");
        }
    }

    /// <summary>Reconciles the authenticated SePay payment-gateway IPN for a captured transfer.</summary>
    public async Task<bool> ReconcileSePayGatewayAsync(SePayGatewayIpn notification, CancellationToken cancellationToken)
    {
        if (!sePayOptions.Value.Enabled || notification.NotificationType != "ORDER_PAID"
            || notification.Order?.Status != "CAPTURED" || notification.Order.Currency != "VND"
            || notification.Transaction?.Type != "PAYMENT" || notification.Transaction.Status != "APPROVED"
            || notification.Transaction.Currency != "VND"
            || !string.Equals(notification.Transaction.PaymentMethod, "BANK_TRANSFER", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(notification.Order.InvoiceNumber)
            || string.IsNullOrWhiteSpace(notification.Transaction.Id)
            || !decimal.TryParse(notification.Order.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var orderAmount)
            || !decimal.TryParse(notification.Transaction.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var transactionAmount)
            || transactionAmount <= 0 || transactionAmount != decimal.Truncate(transactionAmount)
            || transactionAmount > long.MaxValue || orderAmount != transactionAmount)
        {
            logger.LogWarning("Ignored SePay IPN: notification was not a valid captured bank transfer.");
            return false;
        }

        var bankTransactionId = $"SEPAY-PG-{notification.Transaction.Id}";
        var transferReference = notification.Order.InvoiceNumber.Trim();
        try
        {
            return await transaction.ExecuteAsync(async () =>
            {
                var rows = await database.Orders.FromSqlInterpolated(
                    $"SELECT *, xmin FROM ordering.orders WHERE \"TransferReference\" = {transferReference} FOR UPDATE")
                    .ToListAsync(cancellationToken);
                var order = rows.SingleOrDefault();
                if (order is null)
                {
                    logger.LogWarning("Ignored SePay IPN {TransactionId}: no order matched the invoice number.", notification.Transaction.Id);
                    return false;
                }

                var existing = await database.BankTransferReceipts.SingleOrDefaultAsync(
                    x => x.BankTransactionId == bankTransactionId, cancellationToken);
                if (existing is not null)
                    return existing.OrderId == order.Id && existing.Kind == "PAYMENT"
                        && existing.Amount == transactionAmount && orderAmount == order.TotalAmount;

                if (orderAmount != order.TotalAmount || transactionAmount != order.TotalAmount
                    || order.PaymentMethod != "QR" || order.PaymentStatus != PaymentStatus.UNPAID || order.Status != OrderStatus.PENDING)
                {
                    logger.LogWarning("Ignored SePay IPN {TransactionId}: amount or order state did not match.", notification.Transaction.Id);
                    return false;
                }

                order.ConfirmBankTransfer((long)transactionAmount);
                database.BankTransferReceipts.Add(BankTransferReceipt.Create(
                    order.Id, "PAYMENT", bankTransactionId, (long)transactionAmount, SystemActorId));
                await database.SaveChangesAsync(cancellationToken);
                return true;
            }, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            logger.LogInformation("SePay IPN {TransactionId} conflicted with an existing receipt.", notification.Transaction.Id);
            return await database.BankTransferReceipts.AsNoTracking().AnyAsync(receipt =>
                receipt.BankTransactionId == bankTransactionId && receipt.Kind == "PAYMENT"
                && receipt.Amount == transactionAmount && database.Orders.Any(order =>
                    order.Id == receipt.OrderId && order.TransferReference == transferReference
                    && order.TotalAmount == orderAmount), cancellationToken);
        }
    }

    private Task<List<PaymentReceiptDto>> ReceiptsAsync(long orderId, CancellationToken token) => database.BankTransferReceipts
        .AsNoTracking().Where(x => x.OrderId == orderId).OrderBy(x => x.ConfirmedAt)
        .Select(x => new PaymentReceiptDto(x.Kind, x.BankTransactionId, x.Amount, x.ConfirmedBy, x.ConfirmedAt, x.ConfirmedBy == SystemActorId)).ToListAsync(token);

    private string ConfirmationMode() => sePayOptions.Value.Enabled ? "SEPAY_GATEWAY" : "MANUAL";

    private static string SignCheckoutFields(IReadOnlyDictionary<string, string> fields, string secretKey)
    {
        string[] signedFields = ["order_amount", "merchant", "currency", "operation", "order_description",
            "order_invoice_number", "customer_id", "payment_method", "success_url", "error_url", "cancel_url"];
        var signingText = string.Join(',', signedFields
            .Where(name => fields.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value) && value != "0")
            .Select(name => $"{name}={fields[name]}"));
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(signingText));
        return Convert.ToBase64String(signature);
    }

    private static OrderPaymentDto ToDto(OrderEntity order, IReadOnlyList<PaymentReceiptDto> receipts, bool includeQr, string confirmationMode)
    {
        var canPay = order.PaymentMethod == "QR" && order.PaymentStatus == PaymentStatus.UNPAID && order.Status == OrderStatus.PENDING;
        var qr = includeQr && canPay && confirmationMode == "MANUAL" ? VietQrGenerator.CreatePngDataUrl(order.BankBin!, order.BankAccountNumber!,
            order.TotalAmount, order.TransferReference!) : null;
        return new(order.Id, order.OrderNumber, order.Status.ToString(), order.PaymentMethod, order.PaymentStatus.ToString(),
            order.TotalAmount, order.CollectedAmount, order.CollectedAt, order.TransferReference, order.BankName, order.BankBin,
            order.BankAccountNumber, order.BankAccountName, qr, confirmationMode, receipts);
    }
}
