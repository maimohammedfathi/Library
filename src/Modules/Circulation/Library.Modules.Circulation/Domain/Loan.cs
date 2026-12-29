using Library.Shared;

namespace Library.Modules.Circulation.Domain;

internal enum LoanStatus
{
    Active,
    Returned,
    Lost,
}

/// <summary>Aggregate root: one copy lent to one member, from checkout to return (or loss) and fine payment.</summary>
internal sealed class Loan
{
    private Loan() { } // for EF Core

    public Guid Id { get; private set; }
    public Guid CopyId { get; private set; }
    public Guid BookId { get; private set; }

    // Snapshots from the Catalog module, so loan history stays readable without cross-module joins.
    public string BookTitle { get; private set; } = null!;
    public string Barcode { get; private set; } = null!;

    public Guid MemberId { get; private set; }
    public Guid IssuedByStaffId { get; private set; }
    public Guid? ReceivedByStaffId { get; private set; }
    public DateTime BorrowedAt { get; private set; }
    public DateTime DueAt { get; private set; }
    public DateTime? ReturnedAt { get; private set; }
    public int RenewalCount { get; private set; }
    public LoanStatus Status { get; private set; }
    public decimal FineAmount { get; private set; }
    public bool FinePaid { get; private set; }

    public decimal OutstandingFine => FinePaid ? 0 : FineAmount;

    public static Loan Open(
        Guid copyId, Guid bookId, string bookTitle, string barcode,
        Guid memberId, Guid staffId, ILoanPolicy policy, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        CopyId = copyId,
        BookId = bookId,
        BookTitle = bookTitle,
        Barcode = barcode,
        MemberId = memberId,
        IssuedByStaffId = staffId,
        BorrowedAt = now,
        DueAt = now.AddDays(policy.LoanPeriodDays),
        Status = LoanStatus.Active,
    };

    public bool IsOverdue(DateTime now) => Status == LoanStatus.Active && now > DueAt;

    public int DaysOverdue(DateTime now) => DaysLate(DueAt, ReturnedAt ?? now);

    public void Return(Guid staffId, DateTime now, IFineCalculator fines)
    {
        EnsureActive();
        ReturnedAt = now;
        ReceivedByStaffId = staffId;
        Status = LoanStatus.Returned;
        FineAmount = fines.LateReturnFine(DueAt, now);
    }

    public void Renew(DateTime now, ILoanPolicy policy)
    {
        EnsureActive();
        if (IsOverdue(now))
            throw new BusinessRuleException("loan.overdue", "An overdue loan cannot be renewed; return the book first.");
        if (RenewalCount >= policy.MaxRenewals)
            throw new BusinessRuleException("loan.max_renewals", $"This loan was already renewed {RenewalCount} time(s), the maximum for this plan.");

        RenewalCount++;
        DueAt = DueAt.AddDays(policy.LoanPeriodDays);
    }

    public void ReportLost(Guid staffId, DateTime now, IFineCalculator fines)
    {
        EnsureActive();
        ReturnedAt = now;
        ReceivedByStaffId = staffId;
        Status = LoanStatus.Lost;
        FineAmount = fines.LostCopyFine() + fines.LateReturnFine(DueAt, now);
    }

    public void PayFine()
    {
        if (OutstandingFine == 0)
            throw new BusinessRuleException("loan.no_fine", "There is no outstanding fine on this loan.");

        FinePaid = true;
    }

    internal static int DaysLate(DateTime dueAt, DateTime at)
        => at <= dueAt ? 0 : (int)Math.Ceiling((at - dueAt).TotalDays);

    private void EnsureActive()
    {
        if (Status != LoanStatus.Active)
            throw new BusinessRuleException("loan.closed", $"This loan is already {Status}.");
    }
}
