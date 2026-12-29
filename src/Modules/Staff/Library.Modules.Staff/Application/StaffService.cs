using Library.Modules.Staff.Contracts;
using Library.Modules.Staff.Domain;
using Library.Modules.Staff.Infrastructure;
using Library.Shared;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Staff.Application;

internal sealed record HireStaffRequest(string FullName, string Email, string? Phone, StaffRole Role);

internal sealed record ChangeRoleRequest(StaffRole Role);

/// <summary>Application service: one method per use case, each one a single transaction.</summary>
internal sealed class StaffService(StaffDbContext db, TimeProvider clock)
{
    public async Task<StaffMemberDto> HireAsync(HireStaffRequest request, CancellationToken ct)
    {
        var staff = StaffMember.Hire(request.FullName, request.Email, request.Phone, request.Role, clock.UtcNow());

        if (await db.StaffMembers.AnyAsync(s => s.Email == staff.Email, ct))
            throw new BusinessRuleException("staff.email_taken", $"A staff member with email '{staff.Email}' already exists.");

        db.StaffMembers.Add(staff);
        await db.SaveChangesAsync(ct);
        return staff.ToDto();
    }

    public async Task<IReadOnlyList<StaffMemberDto>> ListAsync(StaffRole? role, bool includeInactive, CancellationToken ct)
    {
        var query = db.StaffMembers.AsNoTracking();
        if (role is not null)
            query = query.Where(s => s.Role == role);
        if (!includeInactive)
            query = query.Where(s => s.IsActive);

        var staff = await query.OrderBy(s => s.FullName).ToListAsync(ct);
        return staff.ConvertAll(s => s.ToDto());
    }

    public async Task<StaffMemberDto> GetAsync(Guid id, CancellationToken ct)
        => (await FindAsync(id, ct)).ToDto();

    public async Task<StaffMemberDto> ChangeRoleAsync(Guid id, ChangeRoleRequest request, CancellationToken ct)
    {
        var staff = await FindAsync(id, ct);
        staff.ChangeRole(request.Role);
        await db.SaveChangesAsync(ct);
        return staff.ToDto();
    }

    public async Task<StaffMemberDto> DeactivateAsync(Guid id, CancellationToken ct)
    {
        var staff = await FindAsync(id, ct);
        staff.Deactivate();
        await db.SaveChangesAsync(ct);
        return staff.ToDto();
    }

    private async Task<StaffMember> FindAsync(Guid id, CancellationToken ct)
        => await db.StaffMembers.FirstOrDefaultAsync(s => s.Id == id, ct)
           ?? throw new NotFoundException("Staff member", id);
}

/// <summary>Implements the public facade other modules depend on.</summary>
internal sealed class StaffModuleApi(StaffDbContext db) : IStaffModuleApi
{
    public async Task<StaffMemberDto?> GetAsync(Guid staffId, CancellationToken cancellationToken = default)
    {
        var staff = await db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == staffId, cancellationToken);
        return staff?.ToDto();
    }

    public async Task<IReadOnlyList<StaffMemberDto>> GetManyAsync(IReadOnlyCollection<Guid> staffIds, CancellationToken cancellationToken = default)
    {
        var staff = await db.StaffMembers.AsNoTracking().Where(s => staffIds.Contains(s.Id)).ToListAsync(cancellationToken);
        return staff.ConvertAll(s => s.ToDto());
    }
}
