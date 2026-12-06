using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using PhoneStore.BuildingBlocks.Common;

namespace PhoneStore.Modules.Order.Application.Authorization;

/// <summary>
/// Các thao tác trên một đơn hàng cụ thể, kiểm qua <see cref="IAuthorizationService"/>.
/// </summary>
public static class OrderOperations
{
    /// <summary>Xem chi tiết đơn: chủ đơn (CUSTOMER) hoặc nhân viên (STAFF/ADMIN).</summary>
    public static readonly OperationAuthorizationRequirement View = new() { Name = nameof(View) };

    /// <summary>Hủy đơn: chỉ chính khách hàng đã đặt đơn.</summary>
    public static readonly OperationAuthorizationRequirement Cancel = new() { Name = nameof(Cancel) };
}

/// <summary>
/// Thông tin tối thiểu của đơn hàng cần để quyết định quyền truy cập.
/// </summary>
public sealed record OrderAccessResource(long OrderId, long CustomerId);

/// <summary>
/// Gom luật phân quyền đơn hàng về một chỗ thay vì truyền tay cờ <c>isStaff</c>
/// qua từng tầng. Handler chỉ "Succeed" khi hợp lệ; không gọi Fail để các handler
/// khác (nếu có) vẫn được đánh giá.
/// </summary>
public sealed class OrderAccessHandler
    : AuthorizationHandler<OperationAuthorizationRequirement, OrderAccessResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OperationAuthorizationRequirement requirement,
        OrderAccessResource resource)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        var isOwner = user.IsInRole(AppRoles.Customer) && GetUserId(user) == resource.CustomerId;
        var isStaff = user.IsInRole(AppRoles.Staff) || user.IsInRole(AppRoles.Admin);

        var allowed = requirement.Name switch
        {
            nameof(OrderOperations.View) => isOwner || isStaff,
            nameof(OrderOperations.Cancel) => isOwner,
            _ => false
        };

        if (allowed)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    internal static long? GetUserId(ClaimsPrincipal user)
    {
        var subject = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return long.TryParse(subject, out var userId) ? userId : null;
    }
}
