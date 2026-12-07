using PhoneStore.BuildingBlocks.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using PhoneStore.Modules.Catalog.Domain.Entities;

namespace PhoneStore.Modules.Catalog.Infrastructure.Persistence;

public class CatalogDbContext : DbContext
{
    public const string Schema = "catalog";

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public DbSet<FlashSaleItem> FlashSaleItems => Set<FlashSaleItem>();
    public DbSet<FlashSaleCounter> FlashSaleCounters => Set<FlashSaleCounter>();
    public DbSet<FlashSalePurchase> FlashSalePurchases => Set<FlashSalePurchase>();
    public DbSet<FlashSaleReminder> FlashSaleReminders => Set<FlashSaleReminder>();

    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ConfigureAudit();

        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(e => e.Name).IsUnique();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
        });

        modelBuilder.Entity<Brand>(entity =>
        {
            entity.ToTable("brands");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(e => e.Name).IsUnique();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("products");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Description).HasColumnType("text").HasDefaultValue(string.Empty);
            entity.Property(e => e.SpecificationsJson).HasColumnName("specifications").HasColumnType("jsonb").HasDefaultValue("{}");
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();

            entity.HasIndex(e => e.CategoryId);
            entity.HasIndex(e => e.BrandId);
            entity.HasIndex(e => new { e.IsActive, e.CreatedAt });

            entity.HasMany(e => e.Variants)
                .WithOne()
                .HasForeignKey(v => v.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Images)
                .WithOne()
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductVariant>(entity =>
        {
            entity.ToTable("product_variants");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.Sku).HasMaxLength(64).IsRequired();
            entity.HasIndex(e => e.Sku).IsUnique();
            entity.Property(e => e.Color).HasMaxLength(50).HasDefaultValue(string.Empty);
            entity.Property(e => e.Capacity).HasMaxLength(50).HasDefaultValue(string.Empty);
            entity.Property(e => e.Price).IsRequired();
            entity.Property(e => e.StockQuantity).HasDefaultValue(0);
            entity.Property(e => e.ImageUrl).HasMaxLength(500);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();

            entity.HasIndex(e => new { e.ProductId, e.Color, e.Capacity }).IsUnique();
            entity.HasIndex(e => e.Price);
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("ck_product_variants_price", "\"Price\" >= 0");
                t.HasCheckConstraint("ck_product_variants_stock", "\"StockQuantity\" >= 0");
                t.HasCheckConstraint("ck_product_variants_original_price", "\"OriginalPrice\" IS NULL OR \"OriginalPrice\" >= 0");
            });
        });

        modelBuilder.Entity<ProductImage>(entity =>
        {
            entity.ToTable("product_images");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.ImageUrl).HasMaxLength(500).IsRequired();
            entity.Property(e => e.SortOrder).HasDefaultValue(0);
            entity.HasIndex(e => e.ProductId);
        });

        modelBuilder.Entity<Review>(entity =>
        {
            entity.ToTable("reviews");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.ReviewerName).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Comment).HasMaxLength(1000).IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.ProductId, e.UserId }).IsUnique();
            entity.HasIndex(e => e.UserId);
            entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("ck_reviews_rating", "\"Rating\" BETWEEN 1 AND 5"));
        });

        modelBuilder.Entity<WishlistItem>(entity =>
        {
            entity.ToTable("wishlist_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.UserId, e.ProductId }).IsUnique();
            entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FlashSaleItem>(entity =>
        {
            entity.ToTable("flash_sale_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.PerUserLimit).HasDefaultValue(1);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.ProductVariantId, e.SlotHour }).IsUnique();
            entity.HasIndex(e => new { e.SlotHour, e.IsActive });
            entity.HasOne<ProductVariant>().WithMany().HasForeignKey(e => e.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("ck_flash_sale_items_slot", "\"SlotHour\" IN (0, 9, 12, 15, 18, 21)");
                t.HasCheckConstraint("ck_flash_sale_items_price", "\"FlashPrice\" >= 0");
                t.HasCheckConstraint("ck_flash_sale_items_quota", "\"Quota\" > 0");
                t.HasCheckConstraint("ck_flash_sale_items_limit", "\"PerUserLimit\" > 0");
            });
        });

        modelBuilder.Entity<FlashSaleCounter>(entity =>
        {
            entity.ToTable("flash_sale_counters");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.FlashSaleItemId, e.SaleDate }).IsUnique();
            entity.HasOne<FlashSaleItem>().WithMany().HasForeignKey(e => e.FlashSaleItemId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("ck_flash_sale_counters_sold", "\"Sold\" >= 0"));
        });

        modelBuilder.Entity<FlashSalePurchase>(entity =>
        {
            entity.ToTable("flash_sale_purchases");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.FlashSaleItemId, e.SaleDate, e.UserId });
            entity.HasIndex(e => e.OrderId);
            entity.HasOne<FlashSaleItem>().WithMany().HasForeignKey(e => e.FlashSaleItemId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("ck_flash_sale_purchases_quantity", "\"Quantity\" > 0"));
        });

        modelBuilder.Entity<FlashSaleReminder>(entity =>
        {
            entity.ToTable("flash_sale_reminders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityAlwaysColumn();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").IsRequired();
            entity.HasIndex(e => new { e.UserId, e.FlashSaleItemId }).IsUnique();
            entity.HasOne<FlashSaleItem>().WithMany().HasForeignKey(e => e.FlashSaleItemId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
