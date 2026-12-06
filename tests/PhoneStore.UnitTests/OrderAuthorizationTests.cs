using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.Modules.Order.Application.Authorization;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Infrastructure.Persistence;
using Xunit;

namespace PhoneStore.UnitTests;

/// <summary>
/// Luật phân quyền đơn hàng (OrderAccessHandler), nhận diện trùng mã đơn (23505)
/// và ghi người thao tác (ChangedBy) vào lịch sử trạng thái.
/// </summary>
public class OrderAuthorizationTests
{
    private const long OwnerId = 10;
    private static readonly OrderAccessResource OwnOrder = new(OrderId: 1, CustomerId: OwnerId);

    // ---------------- OrderAccessHandler ----------------

    [Theory]
    [InlineData(AppRoles.Customer, OwnerId, true)]
    [InlineData(AppRoles.Customer, 99, false)]
    [InlineData(AppRoles.Staff, 99, true)]
    [InlineData(AppRoles.Admin, 99, true)]
    public async Task View_is_allowed_for_owner_and_staff_only(string role, long userId, bool expected)
    {
        var succeeded = await AuthorizeAsync(User(role, userId), OrderOperations.View);

        succeeded.Should().Be(expected);
    }

    [Theory]
    [InlineData(AppRoles.Customer, OwnerId, true)]
    [InlineData(AppRoles.Customer, 99, false)]
    [InlineData(AppRoles.Staff, 99, false)]
    [InlineData(AppRoles.Admin, 99, false)]
    public async Task Cancel_is_allowed_for_the_owner_only(string role, long userId, bool expected)
    {
        var succeeded = await AuthorizeAsync(User(role, userId), OrderOperations.Cancel);

        succeeded.Should().Be(expected);
    }

    [Fact]
    public async Task Staff_account_with_same_id_as_customer_is_not_treated_as_owner_for_cancel()
    {
        var succeeded = await AuthorizeAsync(User(AppRoles.Staff, OwnerId), OrderOperations.Cancel);

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Anonymous_user_is_never_allowed()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        (await AuthorizeAsync(anonymous, OrderOperations.View)).Should().BeFalse();
        (await AuthorizeAsync(anonymous, OrderOperations.Cancel)).Should().BeFalse();
    }

    [Fact]
    public async Task Unknown_operation_is_denied()
    {
        var unknown = new OperationAuthorizationRequirement { Name = "Delete" };

        (await AuthorizeAsync(User(AppRoles.Admin, 1), unknown)).Should().BeFalse();
    }

    // ---------------- Trùng mã đơn (23505) ----------------

    [Fact]
    public void Unique_violation_on_order_number_index_is_detected()
    {
        var exception = DbUpdateFailure(PostgresErrorCodes.UniqueViolation, OrderNumberConflict.IndexName);

        OrderNumberConflict.IsOrderNumberUniqueViolation(exception).Should().BeTrue();
    }

    [Fact]
    public void Unique_violation_on_another_index_is_not_treated_as_order_number_conflict()
    {
        var exception = DbUpdateFailure(PostgresErrorCodes.UniqueViolation, "IX_orders_CartId");

        OrderNumberConflict.IsOrderNumberUniqueViolation(exception).Should().BeFalse();
    }

    [Fact]
    public void Other_database_errors_are_not_treated_as_order_number_conflict()
    {
        var checkViolation = DbUpdateFailure(PostgresErrorCodes.CheckViolation, OrderNumberConflict.IndexName);
        var noInner = new DbUpdateException("lỗi khác");

        OrderNumberConflict.IsOrderNumberUniqueViolation(checkViolation).Should().BeFalse();
        OrderNumberConflict.IsOrderNumberUniqueViolation(noInner).Should().BeFalse();
    }

    // ---------------- ChangedBy ----------------

    [Fact]
    public void Status_history_records_customer_on_create_and_actor_on_each_transition()
    {
        const long staffId = 77;
        var order = NewOrder(customerId: OwnerId);

        order.Confirm(null, staffId);
        order.Ship("GHN", "GHN1", null, staffId);
        order.Deliver(order.TotalAmount, null, staffId);

        var histories = order.StatusHistories.ToList();
        histories[0].ChangedBy.Should().Be(OwnerId);
        histories.Skip(1).Should().OnlyContain(h => h.ChangedBy == staffId);
    }

    [Fact]
    public void Cancel_and_failed_delivery_record_the_actor()
    {
        var cancelled = NewOrder(customerId: OwnerId);
        cancelled.Cancel("Đổi ý", OwnerId);
        cancelled.StatusHistories.Last().ChangedBy.Should().Be(OwnerId);

        var failed = NewOrder(customerId: OwnerId);
        failed.Confirm(null, 5);
        failed.Ship(null, null, null, 5);
        failed.MarkDeliveryFailed("Khách không nhận", cancelOrder: true, changedBy: 6);
        failed.StatusHistories.Last().ChangedBy.Should().Be(6);
    }

    // ---------------- helpers ----------------

    private static async Task<bool> AuthorizeAsync(ClaimsPrincipal user, OperationAuthorizationRequirement operation)
    {
        var context = new AuthorizationHandlerContext([operation], user, OwnOrder);
        await new OrderAccessHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    private static ClaimsPrincipal User(string role, long userId)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)],
            authenticationType: "Test");
        return new ClaimsPrincipal(identity);
    }

    private static DbUpdateException DbUpdateFailure(string sqlState, string constraintName)
    {
        var postgres = new PostgresException(
            "duplicate key value", "ERROR", "ERROR", sqlState, constraintName: constraintName);
        return new DbUpdateException("save failed", postgres);
    }

    private static Order NewOrder(long customerId)
    {
        return Order.Create(
            "ORD-TEST-001",
            customerId,
            "Nguyễn Văn A",
            "0912345678",
            "123 Lê Lợi, Quận 1",
            null,
            [new OrderItemDraft(1, "iPhone 15", "IP15-128", 20_000_000, 1)]);
    }
}
