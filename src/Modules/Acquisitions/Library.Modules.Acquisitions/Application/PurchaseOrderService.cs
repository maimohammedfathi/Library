using Library.Modules.Acquisitions.Domain;
using Library.Modules.Acquisitions.Infrastructure;
using Library.Modules.Catalog.Contracts;
using Library.Modules.Staff.Contracts;
using Library.Shared;
using Library.Shared.Events;
using Microsoft.EntityFrameworkCore;

namespace Library.Modules.Acquisitions.Application;

internal sealed record PurchaseOrderLineRequest(Guid BookId, int Quantity, decimal UnitPrice);

internal sealed record CreatePurchaseOrderRequest(string SupplierName, Guid StaffId, IReadOnlyList<PurchaseOrderLineRequest> Lines);

internal sealed record PurchaseOrderLineResponse(Guid BookId, string BookTitle, int Quantity, decimal UnitPrice, decimal LineTotal);

internal sealed record PurchaseOrderResponse(
    Guid Id, string OrderNumber, string SupplierName, PurchaseOrderStatus Status, Guid CreatedByStaffId,
    DateTime CreatedAt, DateTime? OrderedAt, DateTime? ReceivedAt, decimal Total,
    IReadOnlyList<PurchaseOrderLineResponse> Lines);

internal sealed record PurchaseSuggestion(Guid BookId, string Isbn, string Title, int UsableCopies, int MinimumCopies, int SuggestedQuantity);

internal sealed class PurchaseOrderService(
    AcquisitionsDbContext db,
    ICatalogModuleApi catalog,
    IStaffModuleApi staff,
    IEventBus eventBus,
    TimeProvider clock)
{
    /// <summary>Only a Director or a SectionSupervisor may spend the library's budget.</summary>
    public async Task<PurchaseOrderResponse> CreateAsync(CreatePurchaseOrderRequest request, CancellationToken ct)
    {
        var buyer = await staff.GetAsync(request.StaffId, ct) ?? throw new NotFoundException("Staff member", request.StaffId);
        if (!buyer.CanSupervise)
            throw new BusinessRuleException("purchase_order.not_allowed",
                $"{buyer.FullName} ({buyer.Role}) is not allowed to create purchase orders.");

        var order = PurchaseOrder.Create(request.SupplierName, buyer.Id, clock.UtcNow());
        foreach (var line in request.Lines ?? [])
        {
            var book = await catalog.GetBookAsync(line.BookId, ct) ?? throw new NotFoundException("Book", line.BookId);
            order.AddLine(book.BookId, book.Title, line.Quantity, line.UnitPrice);
        }

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return ToResponse(order);
    }

    public async Task<IReadOnlyList<PurchaseOrderResponse>> ListAsync(PurchaseOrderStatus? status, CancellationToken ct)
    {
        var query = db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        if (status is not null)
            query = query.Where(o => o.Status == status);

        var orders = await query.OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
        return orders.ConvertAll(ToResponse);
    }

    public async Task<PurchaseOrderResponse> GetAsync(Guid id, CancellationToken ct) => ToResponse(await FindAsync(id, ct));

    public async Task<PurchaseOrderResponse> SubmitAsync(Guid id, CancellationToken ct)
    {
        var order = await FindAsync(id, ct);
        order.Submit(clock.UtcNow());
        await db.SaveChangesAsync(ct);
        return ToResponse(order);
    }

    public async Task<PurchaseOrderResponse> ReceiveAsync(Guid id, CancellationToken ct)
    {
        var order = await FindAsync(id, ct);
        var received = order.Receive(clock.UtcNow());
        await db.SaveChangesAsync(ct);

        // Published after our own commit. In production use an Outbox so the event survives a crash right here.
        await eventBus.PublishAsync(received, ct);
        return ToResponse(order);
    }

    public async Task<PurchaseOrderResponse> CancelAsync(Guid id, CancellationToken ct)
    {
        var order = await FindAsync(id, ct);
        order.Cancel(clock.UtcNow());
        await db.SaveChangesAsync(ct);
        return ToResponse(order);
    }

    /// <summary>Turns the catalog's shortage report into a ready-made shopping list.</summary>
    public async Task<IReadOnlyList<PurchaseSuggestion>> SuggestAsync(CancellationToken ct)
        => (await catalog.GetShortagesAsync(ct))
            .Select(s => new PurchaseSuggestion(s.BookId, s.Isbn, s.Title, s.UsableCopies, s.MinimumCopies, s.Needed))
            .ToList();

    private async Task<PurchaseOrder> FindAsync(Guid id, CancellationToken ct)
        => await db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
           ?? throw new NotFoundException("Purchase order", id);

    private static PurchaseOrderResponse ToResponse(PurchaseOrder o) => new(
        o.Id, o.OrderNumber, o.SupplierName, o.Status, o.CreatedByStaffId, o.CreatedAt, o.OrderedAt, o.ReceivedAt, o.Total,
        o.Lines.Select(l => new PurchaseOrderLineResponse(l.BookId, l.BookTitle, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
}
