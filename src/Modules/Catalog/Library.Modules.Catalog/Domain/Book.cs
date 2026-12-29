using System.Security.Cryptography;
using Library.Modules.Catalog.Contracts;
using Library.Shared;

namespace Library.Modules.Catalog.Domain;

internal enum CopySource
{
    Initial,
    Purchase,
    Donation,
}

/// <summary>Aggregate root: a title in the catalog, together with its physical copies.</summary>
internal sealed class Book
{
    private readonly List<BookCopy> _copies = [];

    private Book() { } // for EF Core

    public Guid Id { get; private set; }
    public string Isbn { get; private set; } = null!;
    public string Title { get; private set; } = null!;
    public string Author { get; private set; } = null!;
    public string? Publisher { get; private set; }
    public int? PublishedYear { get; private set; }
    public Guid SectionId { get; private set; }

    /// <summary>Below this number of usable copies the book is reported as a shortage.</summary>
    public int MinimumCopies { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public IReadOnlyCollection<BookCopy> Copies => _copies;

    public static Book Create(
        string isbn, string title, string author, string? publisher, int? publishedYear,
        Guid sectionId, int minimumCopies, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        Isbn = NormalizeIsbn(isbn),
        Title = Guard.NotEmpty(title, nameof(Title), 300),
        Author = Guard.NotEmpty(author, nameof(Author)),
        Publisher = string.IsNullOrWhiteSpace(publisher) ? null : Guard.NotEmpty(publisher, nameof(Publisher)),
        PublishedYear = publishedYear,
        SectionId = Guard.NotEmpty(sectionId, nameof(SectionId)),
        MinimumCopies = Guard.NotNegative(minimumCopies, nameof(MinimumCopies)),
        CreatedAt = now,
    };

    public IReadOnlyList<BookCopy> AddCopies(int count, CopySource source, decimal? unitPrice, DateTime now)
    {
        Guard.Positive(count, "Count");
        var added = Enumerable.Range(0, count).Select(_ => BookCopy.Create(Id, source, unitPrice, now)).ToList();
        _copies.AddRange(added);
        return added;
    }

    public void SetMinimumCopies(int minimumCopies) => MinimumCopies = Guard.NotNegative(minimumCopies, nameof(MinimumCopies));

    private static string NormalizeIsbn(string isbn)
    {
        var digits = new string(Guard.NotEmpty(isbn, nameof(Isbn), 20).Where(c => char.IsDigit(c) || c is 'X' or 'x').ToArray()).ToUpperInvariant();
        return digits.Length is 10 or 13
            ? digits
            : throw new ValidationException("ISBN must have 10 or 13 digits.");
    }
}

/// <summary>One physical copy on the shelf. Its state machine is guarded here, not in the caller.</summary>
internal sealed class BookCopy
{
    private BookCopy() { } // for EF Core

    public Guid Id { get; private set; }
    public Guid BookId { get; private set; }
    public string Barcode { get; private set; } = null!;
    public CopyStatus Status { get; private set; }
    public CopySource Source { get; private set; }
    public decimal? PurchasePrice { get; private set; }
    public DateTime AcquiredAt { get; private set; }

    public static BookCopy Create(Guid bookId, CopySource source, decimal? price, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        BookId = bookId,
        Barcode = $"BC-{RandomNumberGenerator.GetHexString(10)}",
        Status = CopyStatus.Available,
        Source = source,
        PurchasePrice = price is null ? null : Guard.NotNegative(price.Value, "Price"),
        AcquiredAt = now,
    };

    /// <summary>Copies that still belong to the collection (on the shelf or with a member).</summary>
    public bool IsUsable => Status is CopyStatus.Available or CopyStatus.Borrowed;

    public void MarkBorrowed()
    {
        if (Status != CopyStatus.Available)
            throw new BusinessRuleException("copy.not_available", $"Copy {Barcode} is {Status} and cannot be borrowed.");

        Status = CopyStatus.Borrowed;
    }

    public void MarkReturned(bool damaged)
    {
        if (Status != CopyStatus.Borrowed)
            throw new BusinessRuleException("copy.not_borrowed", $"Copy {Barcode} is not borrowed.");

        Status = damaged ? CopyStatus.Damaged : CopyStatus.Available;
    }

    public void MarkLost() => Status = CopyStatus.Lost;

    /// <summary>Manual change by staff (repair, write-off...). Lending goes through Circulation instead.</summary>
    public void ChangeStatus(CopyStatus newStatus)
    {
        Guard.Defined(newStatus, "Status");
        if (Status == CopyStatus.Borrowed)
            throw new BusinessRuleException("copy.is_borrowed", $"Copy {Barcode} is on loan; return it through Circulation first.");
        if (newStatus == CopyStatus.Borrowed)
            throw new BusinessRuleException("copy.use_circulation", "Copies are lent through the Circulation module.");

        Status = newStatus;
    }
}
