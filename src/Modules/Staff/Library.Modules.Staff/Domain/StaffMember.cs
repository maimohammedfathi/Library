using Library.Modules.Staff.Contracts;
using Library.Shared;

namespace Library.Modules.Staff.Domain;

/// <summary>Aggregate root: a person employed by the library.</summary>
internal sealed class StaffMember
{
    private StaffMember() { } // for EF Core

    public Guid Id { get; private set; }
    public string FullName { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string? Phone { get; private set; }
    public StaffRole Role { get; private set; }
    public DateTime HiredAt { get; private set; }
    public bool IsActive { get; private set; }

    public static StaffMember Hire(string fullName, string email, string? phone, StaffRole role, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        FullName = Guard.NotEmpty(fullName, nameof(FullName)),
        Email = Guard.Email(email),
        Phone = string.IsNullOrWhiteSpace(phone) ? null : Guard.NotEmpty(phone, nameof(Phone), 30),
        Role = Guard.Defined(role, nameof(Role)),
        HiredAt = now,
        IsActive = true,
    };

    public void ChangeRole(StaffRole role)
    {
        EnsureActive();
        Role = Guard.Defined(role, nameof(Role));
    }

    public void Deactivate()
    {
        EnsureActive();
        IsActive = false;
    }

    public StaffMemberDto ToDto() => new(Id, FullName, Email, Role, IsActive);

    private void EnsureActive()
    {
        if (!IsActive)
            throw new BusinessRuleException("staff.inactive", $"Staff member '{FullName}' is no longer active.");
    }
}
