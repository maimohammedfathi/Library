namespace Library.Modules.Staff.Contracts;

/// <summary>
/// Library staff hierarchy:
/// Director runs the whole library; a SectionSupervisor heads one or more sections;
/// a Librarian works the circulation desk (lending and returns).
/// </summary>
public enum StaffRole
{
    Director,
    SectionSupervisor,
    Librarian,
}

public sealed record StaffMemberDto(Guid Id, string FullName, string Email, StaffRole Role, bool IsActive)
{
    /// <summary>Directors and section supervisors may head a section and approve purchases.</summary>
    public bool CanSupervise => IsActive && Role is StaffRole.Director or StaffRole.SectionSupervisor;
}

/// <summary>Facade that other modules use to query staff, without seeing the Staff module's internals.</summary>
public interface IStaffModuleApi
{
    Task<StaffMemberDto?> GetAsync(Guid staffId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffMemberDto>> GetManyAsync(IReadOnlyCollection<Guid> staffIds, CancellationToken cancellationToken = default);
}
