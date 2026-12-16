using PhoneStore.BuildingBlocks.Contracts.Catalog;
using PhoneStore.BuildingBlocks.Domain;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Cart.Application.DTOs;
using PhoneStore.Modules.Cart.Domain.Enums;
using PhoneStore.Modules.Cart.Infrastructure.Repositories;
using CartEntity = PhoneStore.Modules.Cart.Domain.Entities.Cart;
using CartItemEntity = PhoneStore.Modules.Cart.Domain.Entities.CartItem;

namespace PhoneStore.Modules.Cart.Application.Services;

public sealed record CartOwner
{
    public long? UserId { get; private init; }
    public string? GuestKey { get; private init; }

    private CartOwner() { }

    public static CartOwner Customer(long userId) => new() { UserId = userId };
    public static CartOwner Guest(string key) => new() { GuestKey = key };
    public string LockKey => UserId is long id ? $"cart:user:{id}" : $"cart:guest:{GuestKey}";
}

public interface ICartService
{
    Task<Result<CartDto>> GetCartAsync(long userId, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> AddItemAsync(long userId, AddToCartRequest request, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> UpdateItemAsync(long userId, long cartItemId, UpdateCartItemRequest request, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> RemoveItemAsync(long userId, long cartItemId, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> GetCartAsync(CartOwner owner, CancellationToken ct);
    Task<Result<CartDto>> AddItemAsync(CartOwner owner, AddToCartRequest request, CancellationToken ct);
    Task<Result<CartDto>> UpdateItemAsync(CartOwner owner, long cartItemId, UpdateCartItemRequest request, CancellationToken ct);
    Task<Result<CartDto>> RemoveItemAsync(CartOwner owner, long cartItemId, CancellationToken ct);
    Task<IReadOnlyList<string>> MergeGuestAsync(long userId, string guestKey, CancellationToken ct);
}

public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly IProductPricingContract _pricingContract;

    public CartService(ICartRepository cartRepository, IProductPricingContract pricingContract)
    {
        _cartRepository = cartRepository;
        _pricingContract = pricingContract;
    }

    public Task<Result<CartDto>> GetCartAsync(long userId, CancellationToken cancellationToken = default) =>
        GetCartAsync(CartOwner.Customer(userId), cancellationToken);

    public Task<Result<CartDto>> AddItemAsync(long userId, AddToCartRequest request, CancellationToken cancellationToken = default) =>
        AddItemAsync(CartOwner.Customer(userId), request, cancellationToken);

    public Task<Result<CartDto>> UpdateItemAsync(long userId, long cartItemId, UpdateCartItemRequest request, CancellationToken cancellationToken = default) =>
        UpdateItemAsync(CartOwner.Customer(userId), cartItemId, request, cancellationToken);

    public Task<Result<CartDto>> RemoveItemAsync(long userId, long cartItemId, CancellationToken cancellationToken = default) =>
        RemoveItemAsync(CartOwner.Customer(userId), cartItemId, cancellationToken);

    public Task<Result<CartDto>> GetCartAsync(CartOwner owner, CancellationToken ct) =>
        RunForOwnerAsync(owner, async () =>
        {
            if (owner.UserId.HasValue)
                return Result.Success(ToDto(await GetOrCreateActiveCartAsync(owner, ct)));

            var guest = await _cartRepository.GetCartByGuestKeyAsync(owner.GuestKey!, ct);
            if (guest is not null && guest.Status != CartStatus.ACTIVE)
                throw new ConflictException("Giỏ khách đã được hợp nhất.", "GUEST_CART_MERGED");
            return Result.Success(ToDto(guest ?? CartEntity.CreateGuest(owner.GuestKey!)));
        }, ct);

    public Task<Result<CartDto>> AddItemAsync(CartOwner owner, AddToCartRequest request, CancellationToken ct) =>
        RunForOwnerAsync(owner, async () =>
        {
            // Catalog owns price and product data.
            var pricing = await _pricingContract.GetVariantPricingAsync(request.ProductVariantId, ct);
            if (pricing is null)
                throw new NotFoundException("Không tìm thấy phiên bản sản phẩm hoặc sản phẩm đã ngừng bán.", "PRODUCT_VARIANT_NOT_FOUND");

            var cart = await GetOrCreateActiveCartAsync(owner, ct);
            if (pricing.FlashSaleItemId is not null)
            {
                var inCart = cart.Items.FirstOrDefault(item => item.ProductVariantId == pricing.ProductVariantId)?.Quantity ?? 0;
                var wanted = inCart + request.Quantity;
                if (pricing.FlashPerUserLimit is int limit && wanted > limit)
                    throw new ValidationException("quantity", $"Sản phẩm flash sale chỉ được mua tối đa {limit} sản phẩm mỗi khung giờ.");
                if (pricing.FlashRemaining is int remaining && wanted > remaining)
                    throw new ValidationException("quantity", $"Flash sale chỉ còn {remaining} suất.");
            }

            cart.AddItem(pricing.ProductVariantId, pricing.ProductName, pricing.Sku, pricing.Price, request.Quantity);
            await _cartRepository.SaveChangesAsync(ct);
            return Result.Success(ToDto(cart));
        }, ct);

    public Task<Result<CartDto>> UpdateItemAsync(CartOwner owner, long cartItemId, UpdateCartItemRequest request, CancellationToken ct) =>
        RunForOwnerAsync(owner, async () =>
        {
            var cart = await GetOrCreateActiveCartAsync(owner, ct);
            var item = FindItem(cart, cartItemId);
            var pricing = await _pricingContract.GetVariantPricingAsync(item.ProductVariantId, ct);
            if (request.Quantity > item.Quantity)
            {
                if (pricing is null)
                    throw new NotFoundException("Sản phẩm không còn được bán.", "PRODUCT_VARIANT_NOT_FOUND");
                if (pricing.FlashSaleItemId is not null
                    && (request.Quantity > (pricing.FlashPerUserLimit ?? int.MaxValue)
                        || request.Quantity > (pricing.FlashRemaining ?? int.MaxValue)))
                    throw new ValidationException("quantity", "Số lượng vượt giới hạn hoặc số suất flash sale còn lại.");
            }
            cart.UpdateItemQuantity(item, request.Quantity);
            await _cartRepository.SaveChangesAsync(ct);
            return Result.Success(ToDto(cart));
        }, ct);

    public Task<Result<CartDto>> RemoveItemAsync(CartOwner owner, long cartItemId, CancellationToken ct) =>
        RunForOwnerAsync(owner, async () =>
        {
            var cart = await GetOrCreateActiveCartAsync(owner, ct);
            cart.RemoveItem(FindItem(cart, cartItemId));
            await _cartRepository.SaveChangesAsync(ct);
            return Result.Success(ToDto(cart));
        }, ct);

    public Task<IReadOnlyList<string>> MergeGuestAsync(long userId, string guestKey, CancellationToken ct)
    {
        var customer = CartOwner.Customer(userId);
        return _cartRepository.InTransactionAsync<IReadOnlyList<string>>(
            [CartOwner.Guest(guestKey).LockKey, customer.LockKey], async () =>
            {
                var guest = await _cartRepository.GetCartByGuestKeyAsync(guestKey, ct);
                if (guest is null || guest.Status != CartStatus.ACTIVE || guest.Items.Count == 0)
                    return [];

                var cart = await GetOrCreateActiveCartAsync(customer, ct);
                var notices = new List<string>();
                foreach (var item in guest.Items)
                {
                    var inCart = cart.Items.FirstOrDefault(line => line.ProductVariantId == item.ProductVariantId)?.Quantity ?? 0;
                    var wanted = inCart + item.Quantity;
                    var limit = CartItemEntity.MaxQuantityPerItem;
                    var pricing = await _pricingContract.GetVariantPricingAsync(item.ProductVariantId, ct);
                    if (pricing?.FlashSaleItemId is not null)
                    {
                        limit = Math.Min(limit, pricing.FlashPerUserLimit ?? limit);
                        limit = Math.Min(limit, pricing.FlashRemaining ?? limit);
                    }

                    var quantity = Math.Max(inCart, Math.Min(wanted, limit));
                    if (quantity > inCart)
                    {
                        cart.AddItem(item.ProductVariantId, pricing?.ProductName ?? item.ProductName,
                            pricing?.Sku ?? item.Sku, pricing?.Price ?? item.UnitPrice, quantity - inCart);
                    }

                    if (quantity < wanted)
                        notices.Add($"{item.ProductName}: số lượng sau khi gộp là {quantity} (yêu cầu {wanted}).");
                }

                guest.MarkAsConverted();
                await _cartRepository.SaveChangesAsync(ct);
                return notices;
            }, ct);
    }

    private Task<T> RunForOwnerAsync<T>(CartOwner owner, Func<Task<T>> operation, CancellationToken ct) =>
        _cartRepository.InTransactionAsync([owner.LockKey], operation, ct);

    private async Task<CartEntity> GetOrCreateActiveCartAsync(CartOwner owner, CancellationToken ct)
    {
        var existing = owner.UserId is long id
            ? await _cartRepository.GetActiveCartByUserAsync(id, ct)
            : await _cartRepository.GetCartByGuestKeyAsync(owner.GuestKey!, ct);
        if (existing is not null)
        {
            if (existing.Status != CartStatus.ACTIVE)
                throw new ValidationException("cart", "Giỏ khách đã được nhập vào tài khoản. Vui lòng tải lại giỏ hàng.");
            return existing;
        }

        var cart = owner.UserId is long userId ? CartEntity.Create(userId) : CartEntity.CreateGuest(owner.GuestKey!);
        await _cartRepository.AddAsync(cart, ct);
        await _cartRepository.SaveChangesAsync(ct);
        return cart;
    }

    private static CartItemEntity FindItem(CartEntity cart, long cartItemId) =>
        cart.Items.FirstOrDefault(item => item.Id == cartItemId)
        ?? throw new NotFoundException("Không tìm thấy sản phẩm trong giỏ hàng.", "CART_ITEM_NOT_FOUND");

    private static CartDto ToDto(CartEntity cart)
    {
        var items = cart.Items.OrderBy(item => item.Id)
            .Select(item => new CartItemDto(item.Id, item.ProductVariantId, item.ProductName,
                item.Sku, item.UnitPrice, item.Quantity, item.Subtotal))
            .ToList();

        return new CartDto(cart.Id, cart.UserId, cart.Status.ToString(), cart.TotalQuantity,
            cart.Subtotal, items, cart.CreatedAt, cart.UpdatedAt);
    }
}
