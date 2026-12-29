namespace Library.Modules.Members.Contracts;

/// <summary>The membership plan. Circulation picks a different loan policy for each plan.</summary>
public enum MembershipType
{
    Student,
    Regular,
    Premium,
}

public enum MemberStatus
{
    Active,
    Suspended,
}

public sealed record MemberDto(
    Guid Id,
    string MembershipNumber,
    string FullName,
    string Email,
    string? Phone,
    MembershipType Type,
    MemberStatus Status,
    string? SuspensionReason,
    DateTime JoinedAt,
    DateTime ExpiresAt);

/// <summary>Facade that other modules use to look up library members.</summary>
public interface IMembersModuleApi
{
    Task<MemberDto?> GetAsync(Guid memberId, CancellationToken cancellationToken = default);
}
