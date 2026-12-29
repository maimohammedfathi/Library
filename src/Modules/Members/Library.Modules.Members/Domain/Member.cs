using System.Security.Cryptography;
using Library.Modules.Members.Contracts;
using Library.Shared;

namespace Library.Modules.Members.Domain;

/// <summary>Aggregate root: a registered library member who can borrow books.</summary>
internal sealed class Member
{
    private const int MembershipLengthInYears = 1;

    private Member() { } // for EF Core

    public Guid Id { get; private set; }
    public string MembershipNumber { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string? Phone { get; private set; }
    public MembershipType Type { get; private set; }
    public MemberStatus Status { get; private set; }
    public string? SuspensionReason { get; private set; }
    public DateTime JoinedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public static Member Register(string fullName, string email, string? phone, MembershipType type, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        MembershipNumber = NewMembershipNumber(now),
        FullName = Guard.NotEmpty(fullName, nameof(FullName)),
        Email = Guard.Email(email),
        Phone = string.IsNullOrWhiteSpace(phone) ? null : Guard.NotEmpty(phone, nameof(Phone), 30),
        Type = Guard.Defined(type, nameof(Type)),
        Status = MemberStatus.Active,
        JoinedAt = now,
        ExpiresAt = now.AddYears(MembershipLengthInYears),
    };

    public void Suspend(string reason)
    {
        if (Status == MemberStatus.Suspended)
            throw new BusinessRuleException("member.already_suspended", "Member is already suspended.");

        Status = MemberStatus.Suspended;
        SuspensionReason = Guard.NotEmpty(reason, "Reason", 500);
    }

    public void Reactivate()
    {
        if (Status == MemberStatus.Active)
            throw new BusinessRuleException("member.already_active", "Member is already active.");

        Status = MemberStatus.Active;
        SuspensionReason = null;
    }

    /// <summary>Extends the membership by one year from today, or from the current expiry if it is still valid.</summary>
    public void RenewMembership(DateTime now)
        => ExpiresAt = (ExpiresAt > now ? ExpiresAt : now).AddYears(MembershipLengthInYears);

    public void ChangeType(MembershipType type) => Type = Guard.Defined(type, nameof(Type));

    public MemberDto ToDto()
        => new(Id, MembershipNumber, FullName, Email, Phone, Type, Status, SuspensionReason, JoinedAt, ExpiresAt);

    private static string NewMembershipNumber(DateTime now)
        => $"LIB-{now:yyyy}-{RandomNumberGenerator.GetHexString(6)}";
}
