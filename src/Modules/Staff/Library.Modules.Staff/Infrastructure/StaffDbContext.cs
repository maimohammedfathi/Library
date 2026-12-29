using Library.Modules.Staff.Domain;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Staff.Infrastructure;

/// <summary>Unit of Work for the Staff module; it maps only to the <c>staff</c> schema.</summary>
internal sealed class StaffDbContext(DbContextOptions<StaffDbContext> options) : DbContext(options)
{
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(StaffModule.Schema);

        modelBuilder.Entity<StaffMember>(staff =>
        {
            staff.ToTable("StaffMembers");
            staff.HasKey(s => s.Id);
            staff.Property(s => s.Id).ValueGeneratedNever();
            staff.Property(s => s.FullName).HasMaxLength(200).IsRequired();
            staff.Property(s => s.Email).HasMaxLength(200).IsRequired();
            staff.HasIndex(s => s.Email).IsUnique();
            staff.Property(s => s.Phone).HasMaxLength(30);
            staff.Property(s => s.Role).HasConversion<string>().HasMaxLength(30);
        });
    }
}
