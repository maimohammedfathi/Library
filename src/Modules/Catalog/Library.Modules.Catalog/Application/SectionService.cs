using Library.Modules.Catalog.Domain;
using Library.Modules.Catalog.Infrastructure;
using Library.Modules.Staff.Contracts;
using Library.Shared;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Catalog.Application;

internal sealed record CreateSectionRequest(string Name, string? Description, string? Location);

internal sealed record AssignSupervisorRequest(Guid StaffId);

internal sealed record SectionResponse(
    Guid Id, string Name, string? Description, string? Location,
    Guid? SupervisorStaffId, string? SupervisorName, int BookCount);

internal sealed class SectionService(CatalogDbContext db, IStaffModuleApi staffModule)
{
    public async Task<SectionResponse> CreateAsync(CreateSectionRequest request, CancellationToken ct)
    {
        var section = Section.Create(request.Name, request.Description, request.Location);

        if (await db.Sections.AnyAsync(s => s.Name == section.Name, ct))
            throw new BusinessRuleException("section.name_taken", $"Section '{section.Name}' already exists.");

        db.Sections.Add(section);
        await db.SaveChangesAsync(ct);
        return (await ToResponsesAsync([section], ct))[0];
    }

    public async Task<IReadOnlyList<SectionResponse>> ListAsync(CancellationToken ct)
    {
        var sections = await db.Sections.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        return await ToResponsesAsync(sections, ct);
    }

    public async Task<SectionResponse> GetAsync(Guid id, CancellationToken ct)
        => (await ToResponsesAsync([await FindAsync(id, ct)], ct))[0];

    /// <summary>Only an active Director or SectionSupervisor can head a section; the Staff module is the source of truth.</summary>
    public async Task<SectionResponse> AssignSupervisorAsync(Guid id, AssignSupervisorRequest request, CancellationToken ct)
    {
        var section = await FindAsync(id, ct);
        var staff = await staffModule.GetAsync(request.StaffId, ct)
                    ?? throw new NotFoundException("Staff member", request.StaffId);

        if (!staff.CanSupervise)
            throw new BusinessRuleException("section.invalid_supervisor",
                $"{staff.FullName} is an inactive or {staff.Role} staff member and cannot supervise a section.");

        section.AssignSupervisor(staff.Id);
        await db.SaveChangesAsync(ct);
        return (await ToResponsesAsync([section], ct))[0];
    }

    public async Task<SectionResponse> RemoveSupervisorAsync(Guid id, CancellationToken ct)
    {
        var section = await FindAsync(id, ct);
        section.RemoveSupervisor();
        await db.SaveChangesAsync(ct);
        return (await ToResponsesAsync([section], ct))[0];
    }

    private async Task<Section> FindAsync(Guid id, CancellationToken ct)
        => await db.Sections.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Section", id);

    private async Task<List<SectionResponse>> ToResponsesAsync(IReadOnlyList<Section> sections, CancellationToken ct)
    {
        var sectionIds = sections.Select(s => s.Id).ToList();
        var bookCounts = await db.Books.AsNoTracking()
            .Where(b => sectionIds.Contains(b.SectionId))
            .GroupBy(b => b.SectionId)
            .Select(g => new { SectionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SectionId, x => x.Count, ct);

        var supervisorIds = sections.Where(s => s.SupervisorStaffId is not null).Select(s => s.SupervisorStaffId!.Value).Distinct().ToList();
        var supervisors = supervisorIds.Count == 0
            ? new Dictionary<Guid, StaffMemberDto>()
            : (await staffModule.GetManyAsync(supervisorIds, ct)).ToDictionary(s => s.Id);

        return sections.Select(s => new SectionResponse(
            s.Id, s.Name, s.Description, s.Location, s.SupervisorStaffId,
            s.SupervisorStaffId is { } staffId && supervisors.TryGetValue(staffId, out var sup) ? sup.FullName : null,
            bookCounts.GetValueOrDefault(s.Id))).ToList();
    }
}
