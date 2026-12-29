using System.Security.Cryptography;
using Library.Modules.Acquisitions.Contracts;
using Library.Shared;

namespace Library.Modules.Acquisitions.Domain;

internal enum PurchaseOrderStatus
{
    Draft,
    Ordered,
    Received,
    Cancelled,
}

/// <summary>
/// Aggregate root: books bought from a supplier.
/// Lifecycle (state machine): Draft → Ordered → Received, or Draft/Ordered → Cancelled.
/// </summary>
internal sealed class PurchaseOrder
{
    private readonly List<PurchaseOrderLine> _lines = [];

    private PurchaseOrder() { } // for EF Core

    public Guid Id { get; private set; }
    public string OrderNumber { get; private set; } = null!;
    public string SupplierName { get; private set; } = null!;
    public PurchaseOrderStatus Status { get; private set; }
    public Guid CreatedByStaffId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? OrderedAt { get; private set; }
    public DateTime? ReceivedAt { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public IReadOnlyCollection<PurchaseOrderLine> Lines => _lines;

    public decimal Total => _lines.Sum(l => l.LineTotal);

    public static PurchaseOrder Create(string supplierName, Guid staffId, DateTime now)
        => new()
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"PO-{now:yyyyMMdd}-{RandomNumberGenerator.GetHexString(4)}",
            SupplierName = Guard.NotEmpty(supplierName, nameof(SupplierName)),
            Status = PurchaseOrderStatus.Draft,
            CreatedByStaffId = Guard.NotEmpty(staffId, "StaffId"),
            CreatedAt = now,
        };

    public void AddLine(Guid bookId, string bookTitle, int quantity, decimal unitPrice)
    {
        EnsureStatus(PurchaseOrderStatus.Draft, "add lines to");
        if (_lines.Any(l => l.BookId == bookId))
            throw new BusinessRuleException("purchase_order.duplicate_book", $"'{bookTitle}' is already on this order.");

        _lines.Add(PurchaseOrderLine.Create(Id, bookId, bookTitle, quantity, unitPrice));
    }

    public void Submit(DateTime now)
    {
        EnsureStatus(PurchaseOrderStatus.Draft, "submit");
        if (_lines.Count == 0)
            throw new BusinessRuleException("purchase_order.empty", "A purchase order needs at least one line.");

        Status = PurchaseOrderStatus.Ordered;
        OrderedAt = now;
    }

    /// <summary>Marks the order as delivered and returns the event that tells the Catalog to shelve the copies.</summary>
    public PurchaseOrderReceivedIntegrationEvent Receive(DateTime now)
    {
        EnsureStatus(PurchaseOrderStatus.Ordered, "receive");
        Status = PurchaseOrderStatus.Received;
        ReceivedAt = now;

        return new PurchaseOrderReceivedIntegrationEvent(
            Id, OrderNumber, _lines.Select(l => new ReceivedBookLine(l.BookId, l.Quantity, l.UnitPrice)).ToList(), now);
    }

    public void Cancel(DateTime now)
    {
        if (Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Ordered))
            throw new BusinessRuleException("purchase_order.invalid_status", $"A {Status} order cannot be cancelled.");

        Status = PurchaseOrderStatus.Cancelled;
        CancelledAt = now;
    }

    private void EnsureStatus(PurchaseOrderStatus expected, string action)
    {
        if (Status != expected)
            throw new BusinessRuleException("purchase_order.invalid_status", $"Cannot {action} a {Status} order; it must be {expected}.");
    }
}

internal sealed class PurchaseOrderLine
{
    private PurchaseOrderLine() { } // for EF Core

    public Guid Id { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid BookId { get; private set; }
    public string BookTitle { get; private set; } = null!;
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    public decimal LineTotal => Quantity * UnitPrice;

    public static PurchaseOrderLine Create(Guid orderId, Guid bookId, string bookTitle, int quantity, decimal unitPrice) => new()
    {
        Id = Guid.NewGuid(),
        PurchaseOrderId = orderId,
        BookId = bookId,
        BookTitle = bookTitle,
        Quantity = Guard.Positive(quantity, nameof(Quantity)),
        UnitPrice = Guard.NotNegative(unitPrice, nameof(UnitPrice)),
    };
}
