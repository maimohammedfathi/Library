using Library.Shared;

namespace Library.Modules.Catalog.Domain;

/// <summary>
/// Aggregate root: a section of the library (Science, Literature, Children...).
/// Each section has at most one supervisor; one supervisor may head several sections.
/// </summary>
internal sealed class Section
{
    private Section() { } // for EF Core

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public string? Location { get; private set; }
    public Guid? SupervisorStaffId { get; private set; }

    public static Section Create(string name, string? description, string? location) => new()
    {
        Id = Guid.NewGuid(),
        Name = Guard.NotEmpty(name, nameof(Name), 100),
        Description = string.IsNullOrWhiteSpace(description) ? null : Guard.NotEmpty(description, nameof(Description), 500),
        Location = string.IsNullOrWhiteSpace(location) ? null : Guard.NotEmpty(location, nameof(Location), 100),
    };

    /// <summary>The caller (application layer) has already checked with the Staff module that this person can supervise.</summary>
    public void AssignSupervisor(Guid staffId) => SupervisorStaffId = Guard.NotEmpty(staffId, "StaffId");

    public void RemoveSupervisor()
    {
        if (SupervisorStaffId is null)
            throw new BusinessRuleException("section.no_supervisor", $"Section '{Name}' has no supervisor.");

        SupervisorStaffId = null;
    }
}
