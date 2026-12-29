using Library.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Catalog.Infrastructure;

/// <summary>Unit of Work for the Catalog module; it maps only to the <c>catalog</c> schema.</summary>
internal sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<BookCopy> Copies => Set<BookCopy>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(CatalogModule.Schema);

        modelBuilder.Entity<Section>(section =>
        {
            section.ToTable("Sections");
            section.HasKey(s => s.Id);
            section.Property(s => s.Id).ValueGeneratedNever();
            section.Property(s => s.Name).HasMaxLength(100).IsRequired();
            section.HasIndex(s => s.Name).IsUnique();
            section.Property(s => s.Description).HasMaxLength(500);
            section.Property(s => s.Location).HasMaxLength(100);
            // SupervisorStaffId points into the Staff module: a plain id, never a cross-module foreign key.
            section.HasIndex(s => s.SupervisorStaffId);
        });

        modelBuilder.Entity<Book>(book =>
        {
            book.ToTable("Books");
            book.HasKey(b => b.Id);
            book.Property(b => b.Id).ValueGeneratedNever();
            book.Property(b => b.Isbn).HasMaxLength(13).IsRequired();
            book.HasIndex(b => b.Isbn).IsUnique();
            book.Property(b => b.Title).HasMaxLength(300).IsRequired();
            book.Property(b => b.Author).HasMaxLength(200).IsRequired();
            book.Property(b => b.Publisher).HasMaxLength(200);
            book.HasOne<Section>().WithMany().HasForeignKey(b => b.SectionId).OnDelete(DeleteBehavior.Restrict);
            book.HasMany(b => b.Copies).WithOne().HasForeignKey(c => c.BookId).OnDelete(DeleteBehavior.Cascade);
            book.Navigation(b => b.Copies).HasField("_copies");
        });

        modelBuilder.Entity<BookCopy>(copy =>
        {
            copy.ToTable("BookCopies");
            copy.HasKey(c => c.Id);
            copy.Property(c => c.Id).ValueGeneratedNever();
            copy.Property(c => c.Barcode).HasMaxLength(20).IsRequired();
            copy.HasIndex(c => c.Barcode).IsUnique();
            copy.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            copy.Property(c => c.Source).HasConversion<string>().HasMaxLength(20);
            copy.Property(c => c.PurchasePrice).HasPrecision(10, 2);
            copy.Ignore(c => c.IsUsable);
        });
    }
}
