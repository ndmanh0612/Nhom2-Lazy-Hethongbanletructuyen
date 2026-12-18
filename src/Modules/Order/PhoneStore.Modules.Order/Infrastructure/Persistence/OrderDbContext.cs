using PhoneStore.BuildingBlocks.Contracts.Order;
using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Order.Domain.Entities;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Infrastructure.Persistence;

public class OrderDbContext : DbContext
{
    public const string Schema = "ordering";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<BankTransferReceipt> BankTransferReceipts => Set<BankTransferReceipt>();

    public DbSet<OrderEntity> Orders => Set<OrderEntity>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistories => Set<OrderStatusHistory>();
    public DbSet<Coupon> Coupons => Set<Coupon>();

    public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options)
    {
    }

    private OrderEntity[] EnqueueCancellationEvents()
    {
        var aggregates = ChangeTracker.Entries<OrderEntity>().Select(x => x.Entity)
            .Where(x => x.DomainEvents.Count > 0).ToArray();
        foreach (var notification in aggregates.SelectMany(x => x.DomainEvents).OfType<OrderCancelled>())
        {
            if (!OutboxMessages.Local.Any(x => x.OrderId == notification.OrderId && x.EventType == nameof(OrderCancelled)))
                OutboxMessages.Add(OutboxMessage.From(notification));
        }
        return aggregates;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var aggregates = EnqueueCancellationEvents();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        foreach (var aggregate in aggregates) aggregate.ClearDomainEvents();
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var aggregates = EnqueueCancellationEvents();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        foreach (var aggregate in aggregates) aggregate.ClearDomainEvents();
        return result;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ConfigureAudit();
        modelBuilder.Entity<BankTransferReceipt>(entity =>
        {
            entity.ToTable("bank_transfer_receipts", table =>
            {
                table.HasCheckConstraint("ck_bank_receipts_kind", "\"Kind\" IN ('PAYMENT', 'REFUND')");
                table.HasCheckConstraint("ck_bank_receipts_amount", "\"Amount\" > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(20);
            entity.Property(x => x.BankTransactionId).HasMaxLength(100);
            entity.HasIndex(x => x.BankTransactionId).IsUnique();
            entity.HasIndex(x => new { x.OrderId, x.Kind }).IsUnique();
            entity.HasOne<OrderEntity>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(100);
            entity.Property(x => x.Payload).HasColumnType("jsonb");
            entity.Property(x => x.LastError).HasMaxLength(200);
            entity.HasIndex(x => new { x.OrderId, x.EventType }).IsUnique();
            entity.HasIndex(x => new { x.NextAttemptAt, x.OccurredAt }).HasFilter("\"ProcessedAt\" IS NULL");
        });

        modelBuilder.Entity<OrderEntity>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.OrderNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.CartId);
            entity.Property(e => e.Carrier).HasMaxLength(100);
            entity.Property(e => e.TrackingNumber).HasMaxLength(64);
            entity.Property(e => e.CollectedAmount);
            entity.Property(e => e.CollectedAt);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.PaymentMethod).HasMaxLength(20).IsRequired();
            entity.Property(e => e.PaymentStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.TransferReference).HasMaxLength(25);
            entity.Property(e => e.BankBin).HasMaxLength(6);
            entity.Property(e => e.BankName).HasMaxLength(100);
            entity.Property(e => e.BankAccountNumber).HasMaxLength(19);
            entity.Property(e => e.BankAccountName).HasMaxLength(100);
            entity.HasIndex(e => e.TransferReference).IsUnique();
            // xmin is PostgreSQL's system version, so confirmation/cancellation races cannot lose a payment update.
            entity.Property<uint>("xmin").IsRowVersion();
            entity.Property(e => e.ReceiverName).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ReceiverPhone).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ShippingAddress).HasMaxLength(500).IsRequired();
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.Property(e => e.CancelReason).HasMaxLength(500);
            entity.Property(e => e.CouponCode).HasMaxLength(32);
            entity.Property(e => e.DiscountAmount).HasDefaultValue(0L).IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();

            entity.HasIndex(e => e.OrderNumber).IsUnique();
            entity.HasIndex(e => new { e.CustomerId, e.CreatedAt });
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("ck_orders_status", "\"Status\" IN ('PENDING', 'CONFIRMED', 'SHIPPING', 'DELIVERED', 'DELIVERY_FAILED', 'CANCELLED')");
                t.HasCheckConstraint("ck_orders_amounts", "\"Subtotal\" >= 0 AND \"ShippingFee\" >= 0 AND \"TotalAmount\" >= 0");
                t.HasCheckConstraint("ck_orders_payment_method", "\"PaymentMethod\" IN ('COD', 'QR')");
                t.HasCheckConstraint("ck_orders_payment_status", "\"PaymentStatus\" IN ('UNPAID', 'PAID', 'REFUND_PENDING', 'REFUNDED')");
                t.HasCheckConstraint("ck_orders_qr_account", "\"PaymentMethod\" <> 'QR' OR (\"TransferReference\" IS NOT NULL AND \"BankBin\" IS NOT NULL AND \"BankAccountNumber\" IS NOT NULL AND \"BankAccountName\" IS NOT NULL)");
            });
            entity.HasIndex(e => e.CartId);
            entity.HasIndex(e => new { e.Status, e.CreatedAt });

            entity.HasMany(e => e.Items)
                .WithOne(item => item.Order)
                .HasForeignKey(item => item.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.StatusHistories)
                .WithOne(history => history.Order)
                .HasForeignKey(history => history.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Coupon>(entity =>
        {
            entity.ToTable("coupons", t =>
            {
                t.HasCheckConstraint("ck_coupons_type", "\"DiscountType\" IN ('PERCENT', 'FIXED')");
                t.HasCheckConstraint("ck_coupons_value", "\"DiscountValue\" > 0");
                t.HasCheckConstraint("ck_coupons_used", "\"UsedCount\" >= 0");
            });
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).UseIdentityAlwaysColumn();
            entity.Property(c => c.Code).HasMaxLength(32).IsRequired();
            entity.Property(c => c.DiscountType).HasMaxLength(16).IsRequired();
            entity.Property(c => c.IsActive).HasDefaultValue(true).IsRequired();
            entity.Property(c => c.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(c => c.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(c => c.Code).IsUnique();
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("order_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Sku).HasMaxLength(64).IsRequired();
            entity.Property(e => e.UnitPrice).IsRequired();
            entity.Property(e => e.Quantity).IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();

            entity.HasIndex(e => e.OrderId);
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("ck_order_items_quantity", "\"Quantity\" > 0");
                t.HasCheckConstraint("ck_order_items_unit_price", "\"UnitPrice\" >= 0");
            });
        });

        modelBuilder.Entity<OrderStatusHistory>(entity =>
        {
            entity.ToTable("order_status_histories");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.FromStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.Property(e => e.ChangedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();

            entity.HasIndex(e => e.OrderId);
        });
    }
}
