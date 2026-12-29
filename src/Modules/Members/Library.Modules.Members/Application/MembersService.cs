using Library.Modules.Members.Contracts;
using Library.Modules.Members.Domain;
using Library.Modules.Members.Infrastructure;
using Library.Shared;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Members.Application;

internal sealed record RegisterMemberRequest(string FullName, string Email, string? Phone, MembershipType Type);

internal sealed record SuspendMemberRequest(string Reason);

internal sealed record ChangeMembershipTypeRequest(MembershipType Type);

internal sealed class MembersService(MembersDbContext db, TimeProvider clock)
{
    public async Task<MemberDto> RegisterAsync(RegisterMemberRequest request, CancellationToken ct)
    {
        var member = Member.Register(request.FullName, request.Email, request.Phone, request.Type, clock.UtcNow());

        if (await db.Members.AnyAsync(m => m.Email == member.Email, ct))
            throw new BusinessRuleException("member.email_taken", $"A member with email '{member.Email}' already exists.");

        db.Members.Add(member);
        await db.SaveChangesAsync(ct);
        return member.ToDto();
    }

    public async Task<IReadOnlyList<MemberDto>> SearchAsync(string? search, MemberStatus? status, CancellationToken ct)
    {
        var query = db.Members.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(m => m.FullName.ToLower().Contains(term)
                                     || m.Email.Contains(term)
                                     || m.MembershipNumber.ToLower().Contains(term));
        }

        if (status is not null)
            query = query.Where(m => m.Status == status);

        var members = await query.OrderBy(m => m.FullName).ToListAsync(ct);
        return members.ConvertAll(m => m.ToDto());
    }

    public async Task<MemberDto> GetAsync(Guid id, CancellationToken ct) => (await FindAsync(id, ct)).ToDto();

    public Task<MemberDto> SuspendAsync(Guid id, SuspendMemberRequest request, CancellationToken ct)
        => UpdateAsync(id, m => m.Suspend(request.Reason), ct);

    public Task<MemberDto> ReactivateAsync(Guid id, CancellationToken ct)
        => UpdateAsync(id, m => m.Reactivate(), ct);

    public Task<MemberDto> RenewMembershipAsync(Guid id, CancellationToken ct)
        => UpdateAsync(id, m => m.RenewMembership(clock.UtcNow()), ct);

    public Task<MemberDto> ChangeTypeAsync(Guid id, ChangeMembershipTypeRequest request, CancellationToken ct)
        => UpdateAsync(id, m => m.ChangeType(request.Type), ct);

    private async Task<MemberDto> UpdateAsync(Guid id, Action<Member> change, CancellationToken ct)
    {
        var member = await FindAsync(id, ct);
        change(member);
        await db.SaveChangesAsync(ct);
        return member.ToDto();
    }

    private async Task<Member> FindAsync(Guid id, CancellationToken ct)
        => await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw new NotFoundException("Member", id);
}

internal sealed class MembersModuleApi(MembersDbContext db) : IMembersModuleApi
{
    public async Task<MemberDto?> GetAsync(Guid memberId, CancellationToken cancellationToken = default)
    {
        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken);
        return member?.ToDto();
    }
}
