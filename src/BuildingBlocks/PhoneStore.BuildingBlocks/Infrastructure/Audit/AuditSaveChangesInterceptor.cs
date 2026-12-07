using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PhoneStore.BuildingBlocks.Application;

namespace PhoneStore.BuildingBlocks.Infrastructure.Audit;

/// <summary>Allowlisted changes only: never persist passwords, hashes, tokens or request bodies.</summary>
public sealed class AuditSaveChangesInterceptor(IAuditLog audit) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Capture(DbContext? context)
    {
        if (context is null) return;
        context.ChangeTracker.DetectChanges();
        foreach (var entry in context.ChangeTracker.Entries().ToArray())
        {
            var table = entry.Metadata.GetTableName();
            var schema = entry.Metadata.GetSchema();
            var fields = (schema, table) switch
            {
                ("identity", "users") => new[] { "Role", "IsActive", "PasswordHash" },
                ("catalog", "product_variants") => new[] { "Price", "IsActive" },
                ("catalog", "products") => new[] { "IsActive" },
                ("ordering", "orders") => new[] { "CollectedAmount", "PaymentStatus", "Status" },
                _ => Array.Empty<string>()
            };
            if (entry.State == EntityState.Added && schema == "ordering" && table == "orders")
                audit.Record(context, "OrderCreated", table, entry.Property("OrderNumber").CurrentValue!.ToString()!, "{}");
            if (entry.State == EntityState.Added && schema == "catalog" && table == "products")
            {
                var name = entry.Property("Name").CurrentValue!.ToString()!;
                audit.Record(context, "ProductCreated", table, name.Length > 80 ? name[..80] : name, JsonSerializer.Serialize(new { name }));
            }
            if (entry.State == EntityState.Added && schema == "inventory" && table == "stock_movements")
                audit.Record(context, "StockChanged", "product_variants", entry.Property("ProductVariantId").CurrentValue!.ToString()!,
                    JsonSerializer.Serialize(new { type = entry.Property("Type").CurrentValue?.ToString(), quantity = entry.Property("Quantity").CurrentValue,
                        before = entry.Property("QuantityBefore").CurrentValue, after = entry.Property("QuantityAfter").CurrentValue }));
            if (entry.State == EntityState.Added && schema == "ordering" && table == "bank_transfer_receipts")
                audit.Record(context, "BankTransferReconciled", table, entry.Property("Id").CurrentValue!.ToString()!,
                    JsonSerializer.Serialize(new
                    {
                        orderId = entry.Property("OrderId").CurrentValue,
                        kind = entry.Property("Kind").CurrentValue,
                        amount = entry.Property("Amount").CurrentValue,
                        transactionId = entry.Property("BankTransactionId").CurrentValue
                    }));
            if (entry.State == EntityState.Deleted && schema == "catalog" && table is "products" or "product_variants")
                audit.Record(context, "ProductDeleted", table!, entry.Property("Id").CurrentValue!.ToString()!, "{}");
            if (entry.State != EntityState.Modified) continue;
            foreach (var field in fields)
            {
                var property = entry.Property(field);
                if (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue)) continue;
                var action = field switch
                {
                    "Role" => "UserRoleChanged", "PasswordHash" => "UserPasswordChanged",
                    "Price" => "ProductPriceChanged", "CollectedAmount" => Equals(entry.Property("PaymentMethod").CurrentValue, "QR") ? "BankTransferCollected" : "CodCollected",
                    "PaymentStatus" => "PaymentStatusChanged", "Status" => "OrderStatusChanged",
                    _ => schema == "identity" ? "UserLockChanged"
                        : Equals(property.CurrentValue, false) ? "ProductDeleted" : "ProductRestored"
                };
                var changes = field == "PasswordHash" ? "{}" : JsonSerializer.Serialize(new
                {
                    field, before = property.OriginalValue?.ToString(), after = property.CurrentValue?.ToString()
                });
                audit.Record(context, action, table!, entry.Property("Id").CurrentValue!.ToString()!, changes);
            }
        }
    }
}
