using Library.Modules.Acquisitions.Domain;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Acquisitions.Infrastructure;

/// <summary>Unit of Work for the Acquisitions module; it maps only to the <c>acquisitions</c> schema.</summary>
internal sealed class AcquisitionsDbContext(DbContextOptions<AcquisitionsDbContext> options) : DbContext(options)
{
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AcquisitionsModule.Schema);

        modelBuilder.Entity<PurchaseOrder>(order =>
        {
            order.ToTable("PurchaseOrders");
            order.HasKey(o => o.Id);
            order.Property(o => o.Id).ValueGeneratedNever();
            order.Property(o => o.OrderNumber).HasMaxLength(30).IsRequired();
            order.HasIndex(o => o.OrderNumber).IsUnique();
            order.Property(o => o.SupplierName).HasMaxLength(200).IsRequired();
            order.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
            order.Ignore(o => o.Total);
            order.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            order.Navigation(o => o.Lines).HasField("_lines");
        });

        modelBuilder.Entity<PurchaseOrderLine>(line =>
        {
            line.ToTable("PurchaseOrderLines");
            line.HasKey(l => l.Id);
            line.Property(l => l.Id).ValueGeneratedNever();
            line.Property(l => l.BookTitle).HasMaxLength(300).IsRequired();
            line.Property(l => l.UnitPrice).HasPrecision(10, 2);
            line.Ignore(l => l.LineTotal);
        });
    }
}
