using Library.Modules.Catalog.Contracts;
using Library.Modules.Catalog.Domain;
using Library.Modules.Catalog.Infrastructure;
using Library.Shared;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Catalog.Application;

internal sealed record AddBookRequest(
    string Isbn, string Title, string Author, string? Publisher, int? PublishedYear,
    Guid SectionId, int MinimumCopies = 1, int InitialCopies = 0);

internal sealed record AddCopiesRequest(int Count, CopySource Source = CopySource.Donation, decimal? UnitPrice = null);

internal sealed record SetMinimumCopiesRequest(int MinimumCopies);

internal sealed record ChangeCopyStatusRequest(CopyStatus Status);

internal sealed record CopyResponse(Guid Id, Guid BookId, string Barcode, CopyStatus Status, CopySource Source, decimal? PurchasePrice, DateTime AcquiredAt);

internal sealed record BookResponse(
    Guid Id, string Isbn, string Title, string Author, string? Publisher, int? PublishedYear,
    Guid SectionId, int MinimumCopies, int TotalCopies, int AvailableCopies,
    IReadOnlyList<CopyResponse>? Copies);

internal sealed class BookService(CatalogDbContext db, TimeProvider clock)
{
    public async Task<BookResponse> AddAsync(AddBookRequest request, CancellationToken ct)
    {
        var book = Book.Create(request.Isbn, request.Title, request.Author, request.Publisher,
            request.PublishedYear, request.SectionId, request.MinimumCopies, clock.UtcNow());

        if (!await db.Sections.AnyAsync(s => s.Id == book.SectionId, ct))
            throw new NotFoundException("Section", book.SectionId);
        if (await db.Books.AnyAsync(b => b.Isbn == book.Isbn, ct))
            throw new BusinessRuleException("book.isbn_taken", $"A book with ISBN {book.Isbn} is already in the catalog.");

        if (Guard.NotNegative(request.InitialCopies, nameof(request.InitialCopies)) > 0)
            book.AddCopies(request.InitialCopies, CopySource.Initial, null, clock.UtcNow());

        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return ToResponse(book, includeCopies: true);
    }

    public async Task<IReadOnlyList<BookResponse>> SearchAsync(string? search, Guid? sectionId, CancellationToken ct)
    {
        var query = db.Books.AsNoTracking().Include(b => b.Copies).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(b => b.Title.ToLower().Contains(term) || b.Author.ToLower().Contains(term) || b.Isbn.Contains(term));
        }

        if (sectionId is not null)
            query = query.Where(b => b.SectionId == sectionId);

        var books = await query.OrderBy(b => b.Title).ToListAsync(ct);
        return books.ConvertAll(b => ToResponse(b, includeCopies: false));
    }

    public async Task<BookResponse> GetAsync(Guid id, CancellationToken ct)
        => ToResponse(await FindAsync(id, ct), includeCopies: true);

    public async Task<BookResponse> AddCopiesAsync(Guid id, AddCopiesRequest request, CancellationToken ct)
    {
        var book = await FindAsync(id, ct);
        db.Copies.AddRange(book.AddCopies(request.Count, Guard.Defined(request.Source, "Source"), request.UnitPrice, clock.UtcNow()));
        await db.SaveChangesAsync(ct);
        return ToResponse(book, includeCopies: true);
    }

    public async Task<BookResponse> SetMinimumCopiesAsync(Guid id, SetMinimumCopiesRequest request, CancellationToken ct)
    {
        var book = await FindAsync(id, ct);
        book.SetMinimumCopies(request.MinimumCopies);
        await db.SaveChangesAsync(ct);
        return ToResponse(book, includeCopies: true);
    }

    public async Task<CopyResponse> GetCopyAsync(Guid copyId, CancellationToken ct)
        => ToResponse(await FindCopyAsync(copyId, ct));

    public async Task<CopyResponse> ChangeCopyStatusAsync(Guid copyId, ChangeCopyStatusRequest request, CancellationToken ct)
    {
        var copy = await FindCopyAsync(copyId, ct);
        copy.ChangeStatus(request.Status);
        await db.SaveChangesAsync(ct);
        return ToResponse(copy);
    }

    private async Task<Book> FindAsync(Guid id, CancellationToken ct)
        => await db.Books.Include(b => b.Copies).FirstOrDefaultAsync(b => b.Id == id, ct)
           ?? throw new NotFoundException("Book", id);

    private async Task<BookCopy> FindCopyAsync(Guid copyId, CancellationToken ct)
        => await db.Copies.FirstOrDefaultAsync(c => c.Id == copyId, ct) ?? throw new NotFoundException("Copy", copyId);

    private static BookResponse ToResponse(Book b, bool includeCopies) => new(
        b.Id, b.Isbn, b.Title, b.Author, b.Publisher, b.PublishedYear, b.SectionId, b.MinimumCopies,
        b.Copies.Count, b.Copies.Count(c => c.Status == CopyStatus.Available),
        includeCopies ? b.Copies.OrderBy(c => c.AcquiredAt).Select(ToResponse).ToList() : null);

    private static CopyResponse ToResponse(BookCopy c)
        => new(c.Id, c.BookId, c.Barcode, c.Status, c.Source, c.PurchasePrice, c.AcquiredAt);
}
