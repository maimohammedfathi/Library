using Library.Modules.Catalog.Contracts;
using Library.Modules.Catalog.Domain;
using Library.Modules.Catalog.Infrastructure;
using Library.Shared;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Catalog.Application;

internal sealed class CatalogModuleApi(CatalogDbContext db, InventoryService inventory) : ICatalogModuleApi
{
    public async Task<BookSummaryDto?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default)
        => await db.Books.AsNoTracking()
            .Where(b => b.Id == bookId)
            .Select(b => new BookSummaryDto(b.Id, b.Isbn, b.Title, b.Author, b.SectionId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<BookCopyDto?> GetCopyAsync(Guid copyId, CancellationToken cancellationToken = default)
        => await db.Copies.AsNoTracking()
            .Where(c => c.Id == copyId)
            .Join(db.Books, c => c.BookId, b => b.Id, (c, b) => new BookCopyDto(c.Id, b.Id, c.Barcode, b.Title, c.Status))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BookShortageDto>> GetShortagesAsync(CancellationToken cancellationToken = default)
        => (await inventory.GetInventoryAsync(sectionId: null, onlyShortages: true, cancellationToken))
            .Select(r => new BookShortageDto(r.BookId, r.Isbn, r.Title, r.Available + r.Borrowed, r.MinimumCopies, r.Needed))
            .ToList();

    public Task MarkCopyBorrowedAsync(Guid copyId, CancellationToken cancellationToken = default)
        => ChangeAsync(copyId, c => c.MarkBorrowed(), cancellationToken);

    public Task MarkCopyReturnedAsync(Guid copyId, bool damaged, CancellationToken cancellationToken = default)
        => ChangeAsync(copyId, c => c.MarkReturned(damaged), cancellationToken);

    public Task MarkCopyLostAsync(Guid copyId, CancellationToken cancellationToken = default)
        => ChangeAsync(copyId, c => c.MarkLost(), cancellationToken);

    private async Task ChangeAsync(Guid copyId, Action<BookCopy> change, CancellationToken ct)
    {
        var copy = await db.Copies.FirstOrDefaultAsync(c => c.Id == copyId, ct) ?? throw new NotFoundException("Copy", copyId);
        change(copy);
        await db.SaveChangesAsync(ct);
    }
}
