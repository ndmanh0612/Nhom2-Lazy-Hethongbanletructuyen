using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PhoneStore.Modules.Order.Infrastructure.Persistence;

/// <summary>
/// Nhận diện lỗi PostgreSQL 23505 (unique_violation) do trùng mã đơn hàng.
///
/// Mã đơn được kiểm tra trước khi tạo, nhưng hai request checkout đồng thời vẫn có
/// thể sinh trùng mã giữa lúc kiểm tra và lúc INSERT. Khi đó unique index
/// <c>IX_orders_OrderNumber</c> chặn lại và OrderService sinh mã mới rồi thử lại.
/// </summary>
public static class OrderNumberConflict
{
    public const string IndexName = "IX_orders_OrderNumber";

    public static bool IsOrderNumberUniqueViolation(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IndexName
        };
    }
}
