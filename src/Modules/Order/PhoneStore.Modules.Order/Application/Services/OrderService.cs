using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.BuildingBlocks.Contracts.Cart;
using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Contracts.Identity;
using PhoneStore.BuildingBlocks.Contracts.Inventory;
using PhoneStore.BuildingBlocks.Contracts.Order;
using PhoneStore.BuildingBlocks.Domain;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Order.Application.Authorization;
using PhoneStore.Modules.Order.Application.DTOs;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Domain.Enums;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using PhoneStore.Modules.Order.Infrastructure.Repositories;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Application.Services;

public interface IOrderService
{
    Task<Result<OrderDto>> CheckoutAsync(long customerId, CheckoutRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResult<OrderDto>>> GetCodOrdersAsync(OrderFilterQuery query, CancellationToken cancellationToken = default);
    Task<Result<PagedResult<OrderDto>>> GetOrdersAsync(long customerId, OrderFilterQuery query, CancellationToken cancellationToken = default);
    /// <summary>Chi tiết đơn: khách chỉ thấy đơn của mình (khác → 404), nhân viên thấy mọi đơn.</summary>
    Task<Result<OrderDetailDto>> GetOrderAsync(long orderId, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>Hủy đơn: chỉ chủ đơn; đơn của người khác trả 404.</summary>
    Task<Result<OrderDetailDto>> CancelOrderAsync(long orderId, ClaimsPrincipal user, CancelOrderRequest request, CancellationToken cancellationToken = default);

    // FR-10 (N2LHTBLTT-27): Xác nhận và giao hàng. actorId = nhân viên thao tác (lưu vào ChangedBy).
    Task<Result<OrderDetailDto>> ConfirmOrderAsync(long orderId, long actorId, ConfirmOrderRequest request, CancellationToken cancellationToken = default);
    Task<Result<OrderDetailDto>> ShipOrderAsync(long orderId, long actorId, ShipOrderRequest request, CancellationToken cancellationToken = default);

    // FR-11 (N2LHTBLTT-28): Giao thành công / thất bại.
    Task<Result<OrderDetailDto>> DeliverOrderAsync(long orderId, long actorId, DeliverOrderRequest request, CancellationToken cancellationToken = default);
    Task<Result<OrderDetailDto>> FailDeliveryAsync(long orderId, long actorId, DeliveryFailedRequest request, CancellationToken cancellationToken = default);

    // FR-11: Danh sách đơn COD đã thu tiền.
    Task<Result<PagedResult<CodCollectionDto>>> GetCodCollectionsAsync(OrderFilterQuery query, CancellationToken cancellationToken = default);
}

public class OrderService : IOrderService
{
    /// <summary>Số lần thử sinh mã đơn mới khi INSERT bị trùng mã (lỗi 23505).</summary>
    internal const int MaxOrderNumberAttempts = 3;

    private readonly IOrderRepository _orderRepository;
    private readonly ICartContract _cartContract;
    private readonly IProductPricingContract _pricingContract;
    private readonly IInventoryContract _inventoryContract;
    private readonly IFlashSaleContract _flashSaleContract;
    private readonly ICheckoutTransaction _transaction;
    private readonly IAuthorizationService _authorizationService;
    private readonly BankTransferOptions _paymentOptions;
    private readonly ICustomerContactContract? _customerContactContract;
    private readonly IOrderConfirmationEmailSender? _orderConfirmationEmailSender;
    private readonly ILogger<OrderService>? _logger;
    private readonly ICouponService? _couponService;

    public OrderService(
        IOrderRepository orderRepository,
        ICartContract cartContract,
        IProductPricingContract pricingContract,
        IInventoryContract inventoryContract,
        IFlashSaleContract flashSaleContract,
        ICheckoutTransaction transaction,
        IAuthorizationService authorizationService,
        IOptions<BankTransferOptions> paymentOptions,
        ICustomerContactContract? customerContactContract = null,
        IOrderConfirmationEmailSender? orderConfirmationEmailSender = null,
        ILogger<OrderService>? logger = null,
        ICouponService? couponService = null)
    {
        _orderRepository = orderRepository;
        _cartContract = cartContract;
        _pricingContract = pricingContract;
        _inventoryContract = inventoryContract;
        _flashSaleContract = flashSaleContract;
        _transaction = transaction;
        _authorizationService = authorizationService;
        _paymentOptions = paymentOptions.Value;
        _customerContactContract = customerContactContract;
        _orderConfirmationEmailSender = orderConfirmationEmailSender;
        _logger = logger;
        _couponService = couponService;
    }

    /// <summary>
    /// FR-07: Checkout COD.
    ///
    /// N2LHTBLTT-22 / N2LHTBLTT-24: toàn bộ thao tác nằm trong một transaction
    /// (cart + order + inventory) dùng chung connection/transaction để:
    /// - đặt giữ tồn kho trước, thất bại thì rollback và không tạo đơn;
    /// - giỏ hàng chỉ chuyển sang CONVERTED sau khi đơn đã lưu thành công;
    /// - nếu bất kỳ bước nào ném lỗi thì transaction bị hủy và dữ liệu giữ nguyên.
    /// </summary>
    public async Task<Result<OrderDto>> CheckoutAsync(
        long customerId,
        CheckoutRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.PaymentMethod is not ("COD" or "QR"))
            throw new ValidationException("paymentMethod", "Phương thức thanh toán chỉ nhận COD hoặc QR.");
        if (request.PaymentMethod == "QR" && (!_paymentOptions.Enabled || !_paymentOptions.IsValid()))
            throw new ConflictException("Thanh toán QR chưa được cấu hình. Vui lòng chọn COD.", "QR_UNAVAILABLE");
        // Mã đơn có thể trùng khi hai checkout chạy song song (kiểm tra trước rồi mới
        // INSERT). Unique index chặn lại với lỗi 23505: transaction dùng chung rollback
        // toàn bộ (giỏ, đơn, tồn kho, flash sale) nên chỉ cần chạy lại với mã mới.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var order = await _transaction.ExecuteAsync(
                    () => PlaceOrderAsync(customerId, request, cancellationToken),
                    cancellationToken);
                await TrySendOrderEmailAsync(order, (email, fullName) =>
                    _orderConfirmationEmailSender!.SendAsync(email, fullName, order, cancellationToken), cancellationToken);
                return Result.Success(ToDto(order));
            }
            catch (DbUpdateException exception) when (OrderNumberConflict.IsOrderNumberUniqueViolation(exception))
            {
                _orderRepository.ClearTracking();
                if (attempt >= MaxOrderNumberAttempts)
                {
                    throw new ConflictException(
                        "Hệ thống đang bận, không sinh được mã đơn hàng. Vui lòng thử lại.",
                        "ORDER_NUMBER_CONFLICT");
                }
            }
        }
    }

    /// <summary>
    /// Một lần checkout, chạy bên trong <see cref="ICheckoutTransaction"/> (cart + order +
    /// inventory + catalog dùng chung connection/transaction): đọc giỏ, lấy giá mới, lưu đơn,
    /// giữ tồn kho, giữ suất flash sale và đánh dấu giỏ đã chuyển thành đơn. Lỗi ở bất kỳ
    /// bước nào (kể cả trùng mã đơn) đều rollback cả transaction.
    /// </summary>
    private async Task TrySendOrderEmailAsync(
        OrderEntity order,
        Func<string, string, Task> sendAction,
        CancellationToken cancellationToken)
    {
        if (_orderConfirmationEmailSender?.IsConfigured != true || _customerContactContract is null)
            return;

        try
        {
            var customer = await _customerContactContract.GetCustomerContactAsync(order.CustomerId, cancellationToken);
            if (customer is null || string.IsNullOrWhiteSpace(customer.Email))
                return;

            await sendAction(customer.Email, customer.FullName);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Không thể gửi email thông báo đơn hàng {OrderNumber} cho khách {CustomerId}.", order.OrderNumber, order.CustomerId);
        }
    }

    private Task TrySendStatusChangedEmailAsync(OrderEntity order, string? note, CancellationToken cancellationToken)
        => TrySendOrderEmailAsync(order, (email, fullName) =>
            _orderConfirmationEmailSender!.SendStatusChangedAsync(email, fullName, order, note, cancellationToken), cancellationToken);

    private async Task<OrderEntity> PlaceOrderAsync(
        long customerId,
        CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var cart = await _cartContract.GetActiveCartAsync(customerId, cancellationToken);
        if (cart is null || cart.IsEmpty)
        {
            throw new ValidationException("cart", "Giỏ hàng đang trống, không thể checkout.");
        }

        // N2LHTBLTT-24: chống tạo trùng đơn — nếu giỏ hàng đang ACTIVE nhưng đã
        // có đơn được tạo từ chính giỏ này (do retry request) thì trả về đơn cũ.
        var existingOrder = await _orderRepository.GetByCartIdAsync(cart.CartId, cancellationToken);
        if (existingOrder is not null)
        {
            throw new ConflictException(
                "Giỏ hàng này đã được chuyển thành đơn hàng. Vui lòng kiểm tra danh sách đơn hàng.",
                "DUPLICATE_ORDER");
        }

        var selectedItems = cart.Items;
        if (request.CartItemIds is not null)
        {
            var ids = request.CartItemIds.ToHashSet();
            if (ids.Count == 0 || ids.Count != request.CartItemIds.Count || ids.Count > 50 ||
                ids.Any(id => !cart.Items.Any(item => item.CartItemId == id)))
                throw new ValidationException("cartItemIds", "Sản phẩm đã chọn không hợp lệ hoặc giỏ hàng đã thay đổi. Vui lòng chọn lại.");
            selectedItems = cart.Items.Where(item => ids.Contains(item.CartItemId)).ToList();
        }

        // Giá lấy lại từ Catalog lúc checkout để không dùng giá cũ trong giỏ.
        var itemDrafts = new List<OrderItemDraft>(cart.Items.Count);
        var flashItems = new List<FlashSaleReserveItem>();
        foreach (var item in selectedItems)
        {
            var pricing = await _pricingContract.GetVariantPricingAsync(item.ProductVariantId, cancellationToken);
            if (pricing is null)
            {
                throw new ValidationException(
                    "cart",
                    $"Sản phẩm \"{item.ProductName}\" không còn được bán. Vui lòng cập nhật giỏ hàng.");
            }

            // Đang flash sale thì pricing.Price là giá flash sale; phải giữ suất trong cùng giao dịch.
            if (pricing.FlashSaleItemId is long flashItemId)
            {
                if (pricing.FlashPerUserLimit is int perUser && item.Quantity > perUser)
                {
                    throw new ValidationException(
                        "cart",
                        $"\"{item.ProductName}\" đang flash sale, chỉ mua tối đa {perUser} sản phẩm mỗi khung giờ. Vui lòng giảm số lượng.");
                }

                flashItems.Add(new FlashSaleReserveItem(flashItemId, item.Quantity));
            }

            itemDrafts.Add(new OrderItemDraft(
                pricing.ProductVariantId,
                pricing.ProductName,
                pricing.Sku,
                pricing.Price,
                item.Quantity));
        }

        var orderNumber = await GenerateOrderNumberAsync(cancellationToken);

        // N2LHTBLTT-22: đặt giữ tồn kho với khóa dòng (FOR UPDATE) trong module
        // Inventory. Không đủ tồn thì trả false → rollback toàn bộ checkout.
        var stockItems = itemDrafts
            .Select(draft => new StockChangeItem(draft.ProductVariantId, draft.Quantity))
            .ToList();

        // Tạo đơn trước để có OrderId, nhờ vậy biến động tồn kho ghi được
        // liên kết với đơn hàng (truy vết đối soát).
        var order = OrderEntity.Create(
            orderNumber,
            customerId,
            request.ReceiverName,
            request.ReceiverPhone,
            request.ShippingAddress,
            request.Note,
            itemDrafts,
            cart.CartId);

        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            if (_couponService is null)
                throw new ConflictException("Chức năng mã giảm giá chưa khả dụng.", "COUPON_UNAVAILABLE");
            await _couponService.ApplyToOrderAsync(request.CouponCode, order, cancellationToken);
        }

        if (request.PaymentMethod == "QR")
        {
            if (order.TotalAmount > 9_999_999_999_999)
                throw new ValidationException("paymentMethod", "Tổng tiền vượt giới hạn thanh toán QR.");
            order.UseQrPayment(_paymentOptions.BankName, _paymentOptions.BankBin,
                _paymentOptions.AccountNumber, _paymentOptions.AccountName);
        }

        await _orderRepository.AddAsync(order, cancellationToken);
        await _orderRepository.SaveChangesAsync(cancellationToken);

        var reserved = await _inventoryContract.TryReserveStockAsync(stockItems, order.Id, cancellationToken);
        if (!reserved)
        {
            throw new ConflictException(
                "Tồn kho không đủ để thực hiện đơn hàng. Vui lòng kiểm tra lại số lượng.",
                "INSUFFICIENT_STOCK");
        }

        if (flashItems.Count > 0)
        {
            var flashResult = await _flashSaleContract.TryReserveAsync(customerId, order.Id, flashItems, cancellationToken);
            if (!flashResult.Success)
            {
                throw new ConflictException(
                    flashResult.Message ?? "Không thể giữ suất flash sale.",
                    "FLASH_SALE_UNAVAILABLE");
            }
        }

        await _cartContract.MarkAsConvertedAsync(cart.CartId, cancellationToken, request.CartItemIds);

        return order;
    }

    /// <summary>
    /// FR-08: Danh sách đơn hàng của khách hàng, hỗ trợ lọc theo trạng thái / thời gian và phân trang.
    /// </summary>
    public async Task<Result<PagedResult<OrderDto>>> GetOrdersAsync(
        long customerId,
        OrderFilterQuery query,
        CancellationToken cancellationToken = default)
    {
        var paged = await _orderRepository.GetByCustomerPagedAsync(customerId, query, cancellationToken);

        var dtos = paged.Items.Select(ToDto).ToList();
        var result = PagedResult<OrderDto>.Create(dtos, paged.Page, paged.PageSize, paged.TotalCount);

        return Result.Success(result);
    }

    public async Task<Result<OrderDetailDto>> GetOrderAsync(
        long orderId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        // N2LHTBLTT-27: nhân viên (STAFF/ADMIN) xem được đơn của khách để xác nhận /
        // giao hàng / thu COD; khách chỉ xem đơn của mình.
        var order = await LoadAuthorizedOrderAsync(orderId, user, OrderOperations.View, cancellationToken);
        return Result.Success(ToDetailDto(order));
    }

    /// <summary>
    /// FR-09: Hủy đơn. Order phát OrderCancelled event, Inventory nhận event để hoàn tồn kho.
    /// </summary>
    public async Task<Result<OrderDetailDto>> CancelOrderAsync(
        long orderId,
        ClaimsPrincipal user,
        CancelOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await LoadAuthorizedOrderAsync(orderId, user, OrderOperations.Cancel, cancellationToken);

        order.Cancel(request.Reason, order.CustomerId);
        await _orderRepository.SaveChangesAsync(cancellationToken);
        await TrySendStatusChangedEmailAsync(order, request.Reason, cancellationToken);

        // OrderDbContext ghi OrderCancelled vào Outbox trong cùng SaveChanges; OutboxWorker
        // phát lại cho Inventory (hoàn kho) và Catalog (hoàn suất flash sale).

        return Result.Success(ToDetailDto(order));
    }

    // -----------------------------------------------------------------------
    // FR-10 (N2LHTBLTT-27): Xác nhận đơn và chuyển sang giao hàng.
    // -----------------------------------------------------------------------

    public async Task<Result<OrderDetailDto>> ConfirmOrderAsync(
        long orderId,
        long actorId,
        ConfirmOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        }

        order.Confirm(request.Note, actorId);
        await _orderRepository.SaveChangesAsync(cancellationToken);
        await TrySendStatusChangedEmailAsync(order, request.Note, cancellationToken);

        return Result.Success(ToDetailDto(order));
    }

    public async Task<Result<OrderDetailDto>> ShipOrderAsync(
        long orderId,
        long actorId,
        ShipOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        }

        order.Ship(request.Carrier, request.TrackingNumber, request.Note, actorId);
        await _orderRepository.SaveChangesAsync(cancellationToken);
        await TrySendStatusChangedEmailAsync(order, request.Note, cancellationToken);

        return Result.Success(ToDetailDto(order));
    }

    // -----------------------------------------------------------------------
    // FR-11 (N2LHTBLTT-28): Giao thành công (thu COD) và giao thất bại.
    // -----------------------------------------------------------------------

    public async Task<Result<OrderDetailDto>> DeliverOrderAsync(
        long orderId,
        long actorId,
        DeliverOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        }

        order.Deliver(request.CollectedAmount, request.Note, actorId);
        await _orderRepository.SaveChangesAsync(cancellationToken);
        await TrySendStatusChangedEmailAsync(order, request.Note, cancellationToken);

        return Result.Success(ToDetailDto(order));
    }

    public async Task<Result<OrderDetailDto>> FailDeliveryAsync(
        long orderId,
        long actorId,
        DeliveryFailedRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
        }

        order.MarkDeliveryFailed(request.Reason, request.CancelOrder, actorId);
        await _orderRepository.SaveChangesAsync(cancellationToken);
        await TrySendStatusChangedEmailAsync(order, request.Reason, cancellationToken);

        // Huỷ do giao thất bại cũng được ghi vào Outbox để hoàn kho / hoàn suất flash sale.

        return Result.Success(ToDetailDto(order));
    }

    public async Task<Result<PagedResult<OrderDto>>> GetCodOrdersAsync(OrderFilterQuery query, CancellationToken cancellationToken = default)
    {
        var source = _orderRepository.QueryCodOrders();
        if (query.Status.HasValue) source = source.Where(order => order.Status == query.Status.Value);
        if (query.FromDate.HasValue) source = source.Where(order => order.CreatedAt >= query.FromDate.Value);
        if (query.ToDate.HasValue) source = source.Where(order => order.CreatedAt <= query.ToDate.Value);
        var page = Math.Max(1, query.Page);
        var size = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;
        var count = await source.LongCountAsync(cancellationToken);
        var orders = await source.OrderByDescending(order => order.CreatedAt).ThenByDescending(order => order.Id)
            .Skip((page - 1) * size).Take(size).Include(order => order.Items).ToListAsync(cancellationToken);
        return Result.Success(PagedResult<OrderDto>.Create(orders.Select(ToDto).ToList(), page, size, count));
    }

    public async Task<Result<PagedResult<CodCollectionDto>>> GetCodCollectionsAsync(
        OrderFilterQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

        var baseQuery = _orderRepository.QueryDelivered().Where(order => order.PaymentMethod == "COD");

        if (query.FromDate.HasValue)
        {
            var fromDate = query.FromDate.Value;
            baseQuery = baseQuery.Where(order => order.DeliveredAt >= fromDate);
        }

        if (query.ToDate.HasValue)
        {
            var toDate = query.ToDate.Value;
            baseQuery = baseQuery.Where(order => order.DeliveredAt <= toDate);
        }

        var totalCount = await baseQuery.LongCountAsync(cancellationToken);

        var orders = await baseQuery
            .OrderByDescending(order => order.DeliveredAt)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = orders
            .Select(order => new CodCollectionDto(
                order.Id,
                order.OrderNumber,
                order.TotalAmount,
                order.CollectedAmount ?? order.TotalAmount,
                order.CollectedAt ?? order.DeliveredAt ?? order.CreatedAt))
            .ToList();

        return Result.Success(PagedResult<CodCollectionDto>.Create(dtos, page, pageSize, totalCount));
    }

    /// <summary>
    /// Tải đơn trong phạm vi người dùng được phép rồi kiểm quyền thao tác qua
    /// <see cref="OrderAccessHandler"/>:
    /// - nhân viên (policy RequireStaff) tải theo Id;
    /// - khách hàng chỉ tải đơn có CustomerId của mình (lọc ngay trong SQL).
    /// Không thấy đơn hoặc không đủ quyền đều trả 404 để không lộ đơn của người khác.
    /// </summary>
    private async Task<OrderEntity> LoadAuthorizedOrderAsync(
        long orderId,
        ClaimsPrincipal user,
        OperationAuthorizationRequirement operation,
        CancellationToken cancellationToken)
    {
        var userId = OrderAccessHandler.GetUserId(user)
            ?? throw new UnauthorizedException("Vui lòng đăng nhập để sử dụng chức năng này.");

        var isStaff = (await _authorizationService.AuthorizeAsync(user, AuthorizationPolicies.RequireStaff)).Succeeded;

        var order = isStaff
            ? await _orderRepository.GetByIdAsync(orderId, cancellationToken)
            : await _orderRepository.GetByIdForCustomerAsync(orderId, userId, cancellationToken);

        if (order is not null)
        {
            var access = await _authorizationService.AuthorizeAsync(
                user,
                new OrderAccessResource(order.Id, order.CustomerId),
                operation);

            if (access.Succeeded)
            {
                return order;
            }
        }

        throw new NotFoundException("Không tìm thấy đơn hàng.", "ORDER_NOT_FOUND");
    }

    private async Task<string> GenerateOrderNumberAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = $"ORD-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            if (!await _orderRepository.ExistsOrderNumberAsync(candidate, cancellationToken))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Không thể sinh mã đơn hàng duy nhất.");
    }

    private static OrderDto ToDto(OrderEntity order)
    {
        return new OrderDto(
            order.Id,
            order.OrderNumber,
            order.CustomerId,
            order.Status.ToString(),
            order.PaymentMethod,
            order.Subtotal,
            order.ShippingFee,
            order.TotalAmount,
            order.ReceiverName,
            order.ReceiverPhone,
            order.ShippingAddress,
            order.Note,
            order.CancelReason,
            order.CancelledAt,
            order.DeliveredAt,
            order.Carrier,
            order.TrackingNumber,
            order.CollectedAmount,
            order.CollectedAt,
            order.Items
                .OrderBy(item => item.Id)
                .Select(item => new OrderItemDto(
                    item.Id,
                    item.ProductVariantId,
                    item.ProductName,
                    item.Sku,
                    item.UnitPrice,
                    item.Quantity,
                    item.Subtotal))
                .ToList(),
            order.CreatedAt,
            order.PaymentStatus.ToString(),
            order.CouponCode,
            order.DiscountAmount);
    }

    private static OrderDetailDto ToDetailDto(OrderEntity order)
    {
        return new OrderDetailDto(
            order.Id,
            order.OrderNumber,
            order.CustomerId,
            order.Status.ToString(),
            order.PaymentMethod,
            order.Subtotal,
            order.ShippingFee,
            order.TotalAmount,
            order.ReceiverName,
            order.ReceiverPhone,
            order.ShippingAddress,
            order.Note,
            order.CancelReason,
            order.CancelledAt,
            order.DeliveredAt,
            order.Carrier,
            order.TrackingNumber,
            order.CollectedAmount,
            order.CollectedAt,
            order.Items
                .OrderBy(item => item.Id)
                .Select(item => new OrderItemDto(
                    item.Id,
                    item.ProductVariantId,
                    item.ProductName,
                    item.Sku,
                    item.UnitPrice,
                    item.Quantity,
                    item.Subtotal))
                .ToList(),
            order.StatusHistories
                .OrderBy(history => history.ChangedAt)
                .Select(history => new OrderStatusHistoryDto(
                    history.Id,
                    history.FromStatus?.ToString(),
                    history.ToStatus.ToString(),
                    history.Note,
                    history.ChangedAt,
                    history.ChangedBy))
                .ToList(),
            order.CreatedAt,
            order.PaymentStatus.ToString(),
            order.CouponCode,
            order.DiscountAmount);
    }
}
