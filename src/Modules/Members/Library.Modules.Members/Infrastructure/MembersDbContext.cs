using Library.Modules.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Members.Infrastructure;

/// <summary>Unit of Work for the Members module; it maps only to the <c>members</c> schema.</summary>
internal sealed class MembersDbContext(DbContextOptions<MembersDbContext> options) : DbContext(options)
{
    public DbSet<Member> Members => Set<Member>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(MembersModule.Schema);

        modelBuilder.Entity<Member>(member =>
        {
            member.ToTable("Members");
            member.HasKey(m => m.Id);
            member.Property(m => m.Id).ValueGeneratedNever();
            member.Property(m => m.MembershipNumber).HasMaxLength(20).IsRequired();
            member.HasIndex(m => m.MembershipNumber).IsUnique();
            member.Property(m => m.FullName).HasMaxLength(200).IsRequired();
            member.Property(m => m.Email).HasMaxLength(200).IsRequired();
            member.HasIndex(m => m.Email).IsUnique();
            member.Property(m => m.Phone).HasMaxLength(30);
            member.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
            member.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
            member.Property(m => m.SuspensionReason).HasMaxLength(500);
        });
    }
}
