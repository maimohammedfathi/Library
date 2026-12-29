using System.ComponentModel.DataAnnotations;
using Library.Modules.Members.Contracts;
using Microsoft.Extensions.Options;

namespace Library.Modules.Circulation.Domain;

/// <summary>Strategy: lending rules that depend on the member's plan.</summary>
internal interface ILoanPolicy
{
    MembershipType MembershipType { get; }
    int MaxActiveLoans { get; }
    int LoanPeriodDays { get; }
    int MaxRenewals { get; }
}

internal sealed class StudentLoanPolicy : ILoanPolicy
{
    public MembershipType MembershipType => MembershipType.Student;
    public int MaxActiveLoans => 3;
    public int LoanPeriodDays => 14;
    public int MaxRenewals => 1;
}

internal sealed class RegularLoanPolicy : ILoanPolicy
{
    public MembershipType MembershipType => MembershipType.Regular;
    public int MaxActiveLoans => 5;
    public int LoanPeriodDays => 14;
    public int MaxRenewals => 2;
}

internal sealed class PremiumLoanPolicy : ILoanPolicy
{
    public MembershipType MembershipType => MembershipType.Premium;
    public int MaxActiveLoans => 10;
    public int LoanPeriodDays => 21;
    public int MaxRenewals => 3;
}

/// <summary>Picks the policy for a plan. Adding a new plan means adding one class, not editing an if/else chain.</summary>
internal sealed class LoanPolicyResolver(IEnumerable<ILoanPolicy> policies)
{
    private readonly Dictionary<MembershipType, ILoanPolicy> _policies = policies.ToDictionary(p => p.MembershipType);

    public ILoanPolicy For(MembershipType type)
        => _policies.TryGetValue(type, out var policy)
            ? policy
            : throw new InvalidOperationException($"No loan policy is registered for membership type {type}.");
}

/// <summary>Fine amounts, bound from the "Circulation" configuration section (Options pattern).</summary>
internal sealed class CirculationOptions
{
    public const string SectionName = "Circulation";

    [Range(0, 1000)]
    public decimal FinePerDay { get; set; } = 5m;

    [Range(0, 100_000)]
    public decimal LostCopyFee { get; set; } = 300m;

    /// <summary>Members owing more than this cannot borrow until they pay.</summary>
    [Range(0, 100_000)]
    public decimal MaxUnpaidFines { get; set; } = 50m;
}

/// <summary>Strategy: how much a member pays for a late or lost copy.</summary>
internal interface IFineCalculator
{
    decimal LateReturnFine(DateTime dueAt, DateTime returnedAt);

    decimal LostCopyFine();
}

internal sealed class DailyFineCalculator(IOptions<CirculationOptions> options) : IFineCalculator
{
    public decimal LateReturnFine(DateTime dueAt, DateTime returnedAt)
        => Loan.DaysLate(dueAt, returnedAt) * options.Value.FinePerDay;

    public decimal LostCopyFine() => options.Value.LostCopyFee;
}
