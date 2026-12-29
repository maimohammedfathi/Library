using Library.Modules.Circulation.Domain;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Circulation.Infrastructure;

/// <summary>Unit of Work for the Circulation module; it maps only to the <c>circulation</c> schema.</summary>
internal sealed class CirculationDbContext(DbContextOptions<CirculationDbContext> options) : DbContext(options)
{
    public DbSet<Loan> Loans => Set<Loan>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(CirculationModule.Schema);

        modelBuilder.Entity<Loan>(loan =>
        {
            loan.ToTable("Loans");
            loan.HasKey(l => l.Id);
            loan.Property(l => l.Id).ValueGeneratedNever();
            loan.Property(l => l.BookTitle).HasMaxLength(300).IsRequired();
            loan.Property(l => l.Barcode).HasMaxLength(20).IsRequired();
            loan.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
            loan.Property(l => l.FineAmount).HasPrecision(10, 2);
            loan.Ignore(l => l.OutstandingFine);
            loan.HasIndex(l => l.MemberId);
            loan.HasIndex(l => l.CopyId);
            loan.HasIndex(l => new { l.Status, l.DueAt });
        });
    }
}
