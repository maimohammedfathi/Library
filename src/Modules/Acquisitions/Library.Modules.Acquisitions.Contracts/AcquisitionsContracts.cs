using Library.Shared.Events;

namespace Library.Modules.Acquisitions.Contracts;

public sealed record ReceivedBookLine(Guid BookId, int Quantity, decimal UnitPrice);

/// <summary>
/// Published when a purchase order arrives at the library.
/// The Catalog module reacts by adding the new copies to the shelves.
/// </summary>
public sealed record PurchaseOrderReceivedIntegrationEvent(
    Guid PurchaseOrderId,
    string OrderNumber,
    IReadOnlyList<ReceivedBookLine> Lines,
    DateTime ReceivedAt) : IIntegrationEvent;
