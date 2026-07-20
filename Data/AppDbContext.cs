using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhatsAppEnterpriseBot.Models;
using WhatsAppEnterpriseBot.Models.Attributes;
using WhatsAppEnterpriseBot.Models.Enums;

namespace WhatsAppEnterpriseBot.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureTenant(modelBuilder.Entity<Tenant>());
        ConfigureProduct(modelBuilder.Entity<Product>());
        ConfigureInvoice(modelBuilder.Entity<Invoice>());
        ConfigureInvoiceItem(modelBuilder.Entity<InvoiceItem>());
        ConfigureUserSession(modelBuilder.Entity<UserSession>());
    }

    private static void ConfigureTenant(EntityTypeBuilder<Tenant> entity)
    {
        entity.ToTable("Tenants");

        entity.HasKey(t => t.TenantId);
        entity.Property(t => t.TenantId)
            .HasColumnName("TenantId")
            .UseIdentityColumn();

        entity.Property(t => t.BusinessName)
            .HasMaxLength(150)
            .IsRequired();

        entity.Property(t => t.OwnerName)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(t => t.OwnerWhatsApp)
            .HasMaxLength(E164PhoneAttribute.MaxLength)
            .IsRequired();

        entity.Property(t => t.Currency)
            .HasMaxLength(SupportedCurrencyAttribute.MaxLength)
            .IsRequired()
            .HasDefaultValue(SupportedCurrencyAttribute.Default);

        entity.Property(t => t.AccountStatus)
            .HasMaxLength(20)
            .IsRequired()
            .HasConversion<string>()
            .HasDefaultValue(AccountStatus.Trial);

        entity.Property(t => t.ActivationToken)
            .HasMaxLength(64);

        entity.Property(t => t.TrialEndsAt)
            .HasColumnType("datetime2")
            .IsRequired();

        entity.Property(t => t.SubscriptionExpiresAt)
            .HasColumnType("datetime2")
            .IsRequired();

        entity.Property(t => t.CreatedAt)
            .HasColumnType("datetime2")
            .IsRequired()
            .HasDefaultValueSql("GETUTCDATE()");

        entity.HasIndex(t => t.OwnerWhatsApp)
            .IsUnique()
            .HasDatabaseName("IX_Tenants_OwnerWhatsApp");

        entity.HasIndex(t => t.AccountStatus)
            .HasDatabaseName("IX_Tenants_Status");
    }

    private static void ConfigureProduct(EntityTypeBuilder<Product> entity)
    {
        entity.ToTable("Products");

        entity.HasKey(p => p.ProductId);
        entity.Property(p => p.ProductId)
            .HasColumnName("ProductId")
            .UseIdentityColumn();

        entity.Property(p => p.ProductName)
            .HasMaxLength(250)
            .IsRequired();

        entity.Property(p => p.StockQuantity)
            .IsRequired()
            .HasDefaultValue(0);

        entity.Property(p => p.RetailPrice)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        entity.Property(p => p.LowStockThreshold)
            .IsRequired()
            .HasDefaultValue(5);

        entity.Property(p => p.CreatedAt)
            .HasColumnType("datetime2")
            .IsRequired()
            .HasDefaultValueSql("GETUTCDATE()");

        entity.HasOne(p => p.Tenant)
            .WithMany(t => t.Products)
            .HasForeignKey(p => p.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasIndex(p => new { p.TenantId, p.ProductName })
            .HasDatabaseName("IX_Products_Tenant_Search");

        entity.HasIndex(p => new { p.TenantId, p.ProductName })
            .IsUnique()
            .HasDatabaseName("UC_Tenant_Product");
    }

    private static void ConfigureInvoice(EntityTypeBuilder<Invoice> entity)
    {
        entity.ToTable("Invoices");

        entity.HasKey(i => i.InvoiceId);
        entity.Property(i => i.InvoiceId)
            .HasColumnName("InvoiceId")
            .UseIdentityColumn();

        entity.Property(i => i.CustomerPhone)
            .HasMaxLength(E164PhoneAttribute.MaxLength)
            .IsRequired();

        entity.Property(i => i.TaxRate)
            .HasColumnType("decimal(18,2)")
            .IsRequired()
            .HasDefaultValue(0m);

        entity.Property(i => i.TaxAmount)
            .HasColumnType("decimal(18,2)")
            .IsRequired()
            .HasDefaultValue(0m);

        entity.Property(i => i.TotalAmount)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        entity.Property(i => i.InvoicePublicUrl)
            .HasMaxLength(500);

        entity.Property(i => i.CreatedAt)
            .HasColumnType("datetime2")
            .IsRequired()
            .HasDefaultValueSql("GETUTCDATE()");

        entity.HasOne(i => i.Tenant)
            .WithMany(t => t.Invoices)
            .HasForeignKey(i => i.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasIndex(i => new { i.TenantId, i.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_Invoices_Tenant_Date");
    }

    private static void ConfigureInvoiceItem(EntityTypeBuilder<InvoiceItem> entity)
    {
        entity.ToTable("InvoiceItems");

        entity.HasKey(ii => ii.InvoiceItemId);
        entity.Property(ii => ii.InvoiceItemId)
            .HasColumnName("InvoiceItemId")
            .UseIdentityColumn();

        entity.Property(ii => ii.Quantity)
            .IsRequired();

        entity.Property(ii => ii.UnitPrice)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        entity.HasOne(ii => ii.Invoice)
            .WithMany(i => i.Items)
            .HasForeignKey(ii => ii.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(ii => ii.Product)
            .WithMany(p => p.InvoiceItems)
            .HasForeignKey(ii => ii.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureUserSession(EntityTypeBuilder<UserSession> entity)
    {
        entity.ToTable("UserSessions");

        entity.HasKey(us => us.UserSessionId);
        entity.Property(us => us.UserSessionId)
            .UseIdentityColumn();

        entity.Property(us => us.WhatsAppNumber)
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(us => us.CurrentState)
            .HasMaxLength(20)
            .IsRequired()
            .HasConversion<string>()
            .HasDefaultValue(SessionState.Idle);

        entity.Property(us => us.LastUpdatedAt)
            .HasColumnType("datetime2")
            .IsRequired()
            .HasDefaultValueSql("GETUTCDATE()");

        entity.HasOne(us => us.Tenant)
            .WithMany()
            .HasForeignKey(us => us.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasIndex(us => new { us.TenantId, us.LastUpdatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_UserSessions_Tenant_LastUpdated");

        entity.HasIndex(us => new { us.TenantId, us.WhatsAppNumber })
            .IsUnique()
            .HasDatabaseName("UC_UserSessions_Tenant_WhatsAppNumber");
    }
}
