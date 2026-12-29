using Library.Modules.Acquisitions.Contracts;
using Library.Modules.Catalog.Domain;
using Library.Modules.Catalog.Infrastructure;
using Library.Shared.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Library.Modules.Catalog.Application;

/// <summary>When purchased books arrive, put the new copies on the shelves.</summary>
internal sealed class PurchaseOrderReceivedHandler(CatalogDbContext db, ILogger<PurchaseOrderReceivedHandler> logger)
    : IIntegrationEventHandler<PurchaseOrderReceivedIntegrationEvent>
{
    public async Task HandleAsync(PurchaseOrderReceivedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var bookIds = integrationEvent.Lines.Select(l => l.BookId).Distinct().ToList();
        var books = await db.Books.Where(b => bookIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);

        foreach (var line in integrationEvent.Lines)
        {
            if (!books.TryGetValue(line.BookId, out var book))
            {
                logger.LogWarning("Purchase order {Order} references unknown book {BookId}", integrationEvent.OrderNumber, line.BookId);
                continue;
            }

            db.Copies.AddRange(book.AddCopies(line.Quantity, CopySource.Purchase, line.UnitPrice, integrationEvent.ReceivedAt));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Added {Count} purchased copies from order {Order}",
            integrationEvent.Lines.Sum(l => l.Quantity), integrationEvent.OrderNumber);
    }
}
