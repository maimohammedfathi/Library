namespace Library.Modules.Catalog.Contracts;

/// <summary>State of one physical copy of a book.</summary>
public enum CopyStatus
{
    Available,
    Borrowed,
    Damaged,
    Lost,
    Withdrawn,
}

public sealed record BookSummaryDto(Guid BookId, string Isbn, string Title, string Author, Guid SectionId);

public sealed record BookCopyDto(Guid CopyId, Guid BookId, string Barcode, string BookTitle, CopyStatus Status);

/// <summary>A book that has fewer usable copies than the minimum the library wants to keep.</summary>
public sealed record BookShortageDto(Guid BookId, string Isbn, string Title, int UsableCopies, int MinimumCopies, int Needed);

/// <summary>Facade that other modules use to read the catalog and to change the state of a copy.</summary>
public interface ICatalogModuleApi
{
    Task<BookSummaryDto?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default);

    Task<BookCopyDto?> GetCopyAsync(Guid copyId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BookShortageDto>> GetShortagesAsync(CancellationToken cancellationToken = default);

    Task MarkCopyBorrowedAsync(Guid copyId, CancellationToken cancellationToken = default);

    Task MarkCopyReturnedAsync(Guid copyId, bool damaged, CancellationToken cancellationToken = default);

    Task MarkCopyLostAsync(Guid copyId, CancellationToken cancellationToken = default);
}
