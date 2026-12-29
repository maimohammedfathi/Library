using Library.Modules.Catalog.Contracts;
using Library.Modules.Circulation.Domain;
using Library.Modules.Circulation.Infrastructure;
using Library.Modules.Members.Contracts;
using Library.Modules.Staff.Contracts;
using Library.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Library.Modules.Circulation.Application;

internal sealed record BorrowRequest(Guid CopyId, Guid MemberId, Guid StaffId);

internal sealed record ReturnRequest(Guid StaffId, bool Damaged = false);

internal sealed record ReportLostRequest(Guid StaffId);

internal enum LoanFilter
{
    Active,
    Overdue,
    Returned,
    Lost,
}

internal sealed record LoanResponse(
    Guid Id, Guid CopyId, Guid BookId, string BookTitle, string Barcode, Guid MemberId,
    Guid IssuedByStaffId, Guid? ReceivedByStaffId, DateTime BorrowedAt, DateTime DueAt, DateTime? ReturnedAt,
    int RenewalCount, LoanStatus Status, bool IsOverdue, int DaysOverdue, decimal FineAmount, bool FinePaid);

internal sealed record MemberLoansResponse(
    Guid MemberId, int ActiveLoans, int OverdueLoans, decimal OutstandingFines, IReadOnlyList<LoanResponse> Loans);

/// <summary>
/// Orchestrates lending across modules: Members (who borrows), Staff (who issues),
/// Catalog (which copy) and this module's own Loan aggregate.
/// </summary>
internal sealed class LoanService(
    CirculationDbContext db,
    ICatalogModuleApi catalog,
    IMembersModuleApi members,
    IStaffModuleApi staff,
    LoanPolicyResolver policies,
    IFineCalculator fines,
    IOptions<CirculationOptions> options,
    TimeProvider clock)
{
    public async Task<LoanResponse> BorrowAsync(BorrowRequest request, CancellationToken ct)
    {
        var now = clock.UtcNow();
        await EnsureActiveStaffAsync(request.StaffId, ct);

        var member = await members.GetAsync(request.MemberId, ct) ?? throw new NotFoundException("Member", request.MemberId);
        var policy = policies.For(member.Type);
        await EnsureMemberMayBorrowAsync(member, policy, now, ct);

        var copy = await catalog.GetCopyAsync(request.CopyId, ct) ?? throw new NotFoundException("Copy", request.CopyId);
        if (copy.Status != CopyStatus.Available)
            throw new BusinessRuleException("loan.copy_not_available", $"Copy {copy.Barcode} is {copy.Status}.");

        // Two modules, two transactions: reserve the copy first, then undo it if saving the loan fails.
        await catalog.MarkCopyBorrowedAsync(copy.CopyId, ct);
        var loan = Loan.Open(copy.CopyId, copy.BookId, copy.BookTitle, copy.Barcode, member.Id, request.StaffId, policy, now);
        db.Loans.Add(loan);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await catalog.MarkCopyReturnedAsync(copy.CopyId, damaged: false, CancellationToken.None);
            throw;
        }

        return ToResponse(loan, now);
    }

    public async Task<LoanResponse> ReturnAsync(Guid loanId, ReturnRequest request, CancellationToken ct)
    {
        var now = clock.UtcNow();
        await EnsureActiveStaffAsync(request.StaffId, ct);
        var loan = await FindAsync(loanId, ct);

        loan.Return(request.StaffId, now, fines);
        await catalog.MarkCopyReturnedAsync(loan.CopyId, request.Damaged, ct);
        await db.SaveChangesAsync(ct);
        return ToResponse(loan, now);
    }

    public async Task<LoanResponse> RenewAsync(Guid loanId, CancellationToken ct)
    {
        var now = clock.UtcNow();
        var loan = await FindAsync(loanId, ct);
        var member = await members.GetAsync(loan.MemberId, ct) ?? throw new NotFoundException("Member", loan.MemberId);

        loan.Renew(now, policies.For(member.Type));
        await db.SaveChangesAsync(ct);
        return ToResponse(loan, now);
    }

    public async Task<LoanResponse> ReportLostAsync(Guid loanId, ReportLostRequest request, CancellationToken ct)
    {
        var now = clock.UtcNow();
        await EnsureActiveStaffAsync(request.StaffId, ct);
        var loan = await FindAsync(loanId, ct);

        loan.ReportLost(request.StaffId, now, fines);
        await catalog.MarkCopyLostAsync(loan.CopyId, ct);
        await db.SaveChangesAsync(ct);
        return ToResponse(loan, now);
    }

    public async Task<LoanResponse> PayFineAsync(Guid loanId, CancellationToken ct)
    {
        var loan = await FindAsync(loanId, ct);
        loan.PayFine();
        await db.SaveChangesAsync(ct);
        return ToResponse(loan, clock.UtcNow());
    }

    public async Task<LoanResponse> GetAsync(Guid loanId, CancellationToken ct)
        => ToResponse(await FindAsync(loanId, ct), clock.UtcNow());

    public async Task<IReadOnlyList<LoanResponse>> ListAsync(LoanFilter? filter, Guid? memberId, CancellationToken ct)
    {
        var now = clock.UtcNow();
        var query = db.Loans.AsNoTracking();
        if (memberId is not null)
            query = query.Where(l => l.MemberId == memberId);

        query = filter switch
        {
            LoanFilter.Active => query.Where(l => l.Status == LoanStatus.Active),
            LoanFilter.Overdue => query.Where(l => l.Status == LoanStatus.Active && l.DueAt < now),
            LoanFilter.Returned => query.Where(l => l.Status == LoanStatus.Returned),
            LoanFilter.Lost => query.Where(l => l.Status == LoanStatus.Lost),
            _ => query,
        };

        var loans = await query.OrderByDescending(l => l.BorrowedAt).ToListAsync(ct);
        return loans.ConvertAll(l => ToResponse(l, now));
    }

    public async Task<MemberLoansResponse> GetMemberLoansAsync(Guid memberId, CancellationToken ct)
    {
        _ = await members.GetAsync(memberId, ct) ?? throw new NotFoundException("Member", memberId);
        var now = clock.UtcNow();
        var loans = await db.Loans.AsNoTracking().Where(l => l.MemberId == memberId).OrderByDescending(l => l.BorrowedAt).ToListAsync(ct);

        return new MemberLoansResponse(
            memberId,
            loans.Count(l => l.Status == LoanStatus.Active),
            loans.Count(l => l.IsOverdue(now)),
            loans.Sum(l => l.OutstandingFine),
            loans.ConvertAll(l => ToResponse(l, now)));
    }

    private async Task EnsureMemberMayBorrowAsync(MemberDto member, ILoanPolicy policy, DateTime now, CancellationToken ct)
    {
        if (member.Status != MemberStatus.Active)
            throw new BusinessRuleException("loan.member_suspended", $"Member {member.MembershipNumber} is suspended: {member.SuspensionReason}");
        if (member.ExpiresAt < now)
            throw new BusinessRuleException("loan.membership_expired", $"Membership {member.MembershipNumber} expired on {member.ExpiresAt:yyyy-MM-dd}.");

        // Loaded into memory: decimal sums are not portable across database providers.
        var loans = await db.Loans.AsNoTracking().Where(l => l.MemberId == member.Id).ToListAsync(ct);
        var active = loans.Where(l => l.Status == LoanStatus.Active).ToList();

        if (active.Any(l => l.IsOverdue(now)))
            throw new BusinessRuleException("loan.member_has_overdue", "The member must return overdue books before borrowing again.");
        if (active.Count >= policy.MaxActiveLoans)
            throw new BusinessRuleException("loan.limit_reached", $"{member.Type} members may hold at most {policy.MaxActiveLoans} books at a time.");

        var unpaid = loans.Sum(l => l.OutstandingFine);
        if (unpaid > options.Value.MaxUnpaidFines)
            throw new BusinessRuleException("loan.unpaid_fines", $"The member owes {unpaid:0.00} in fines; the limit is {options.Value.MaxUnpaidFines:0.00}.");
    }

    private async Task EnsureActiveStaffAsync(Guid staffId, CancellationToken ct)
    {
        var member = await staff.GetAsync(staffId, ct) ?? throw new NotFoundException("Staff member", staffId);
        if (!member.IsActive)
            throw new BusinessRuleException("staff.inactive", $"{member.FullName} is no longer active.");
    }

    private async Task<Loan> FindAsync(Guid id, CancellationToken ct)
        => await db.Loans.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Loan", id);

    private static LoanResponse ToResponse(Loan l, DateTime now) => new(
        l.Id, l.CopyId, l.BookId, l.BookTitle, l.Barcode, l.MemberId, l.IssuedByStaffId, l.ReceivedByStaffId,
        l.BorrowedAt, l.DueAt, l.ReturnedAt, l.RenewalCount, l.Status, l.IsOverdue(now), l.DaysOverdue(now),
        l.FineAmount, l.FinePaid);
}
