using Library.Modules.Catalog.Contracts;
using Library.Modules.Catalog.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Catalog.Application;

/// <summary>Stock of one title: what is on the shelf, what is out, and what is missing.</summary>
internal sealed record InventoryRow(
    Guid BookId, string Isbn, string Title, Guid SectionId, string SectionName,
    int Total, int Available, int Borrowed, int Damaged, int Lost, int Withdrawn,
    int MinimumCopies, int Needed)
{
    public bool IsShort => Needed > 0;
    public bool IsOutOfStock => Available == 0;
}

internal sealed record SectionInventorySummary(
    Guid SectionId, string SectionName, int Titles, int TotalCopies, int Available, int Borrowed,
    int DamagedOrLost, int TitlesShort);

/// <summary>Read side of the catalog: reports on what the library has and what it is missing.</summary>
internal sealed class InventoryService(CatalogDbContext db)
{
    public async Task<IReadOnlyList<InventoryRow>> GetInventoryAsync(Guid? sectionId, bool onlyShortages, CancellationToken ct)
    {
        var sections = await db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var query = db.Books.AsNoTracking().Include(b => b.Copies).AsQueryable();
        if (sectionId is not null)
            query = query.Where(b => b.SectionId == sectionId);

        var rows = (await query.OrderBy(b => b.Title).ToListAsync(ct)).Select(book =>
        {
            int Count(CopyStatus status) => book.Copies.Count(c => c.Status == status);
            var usable = book.Copies.Count(c => c.IsUsable);
            return new InventoryRow(
                book.Id, book.Isbn, book.Title, book.SectionId, sections.GetValueOrDefault(book.SectionId, "?"),
                book.Copies.Count, Count(CopyStatus.Available), Count(CopyStatus.Borrowed), Count(CopyStatus.Damaged),
                Count(CopyStatus.Lost), Count(CopyStatus.Withdrawn), book.MinimumCopies,
                Needed: Math.Max(0, book.MinimumCopies - usable));
        });

        return (onlyShortages ? rows.Where(r => r.IsShort) : rows).ToList();
    }

    public async Task<IReadOnlyList<SectionInventorySummary>> GetSummaryAsync(CancellationToken ct)
    {
        var rows = await GetInventoryAsync(sectionId: null, onlyShortages: false, ct);
        var sections = await db.Sections.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);

        return sections.ConvertAll(section =>
        {
            var inSection = rows.Where(r => r.SectionId == section.Id).ToList();
            return new SectionInventorySummary(
                section.Id, section.Name, inSection.Count, inSection.Sum(r => r.Total),
                inSection.Sum(r => r.Available), inSection.Sum(r => r.Borrowed),
                inSection.Sum(r => r.Damaged + r.Lost), inSection.Count(r => r.IsShort));
        });
    }
}
