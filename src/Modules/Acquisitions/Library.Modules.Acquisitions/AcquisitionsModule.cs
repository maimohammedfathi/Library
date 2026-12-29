using Library.Modules.Acquisitions.Application;
using Library.Modules.Acquisitions.Domain;
using Library.Modules.Acquisitions.Infrastructure;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Modules.Acquisitions;

public static class AcquisitionsModule
{
    public const string Schema = "acquisitions";

    public static IServiceCollection AddAcquisitionsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AcquisitionsDbContext>(configuration, Schema);
        services.AddScoped<PurchaseOrderService>();
        return services;
    }

    public static IEndpointRouteBuilder MapAcquisitionsModule(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/purchase-orders").WithTags("Acquisitions");

        group.MapPost("/", async (CreatePurchaseOrderRequest request, PurchaseOrderService service, CancellationToken ct) =>
        {
            var order = await service.CreateAsync(request, ct);
            return Results.Created($"/api/purchase-orders/{order.Id}", order);
        }).WithSummary("Create a draft purchase order (Director or SectionSupervisor only)");

        group.MapGet("/", (PurchaseOrderStatus? status, PurchaseOrderService service, CancellationToken ct)
            => service.ListAsync(status, ct))
            .WithSummary("List purchase orders: what was bought, from whom and for how much");

        group.MapGet("/suggestions", (PurchaseOrderService service, CancellationToken ct) => service.SuggestAsync(ct))
            .WithSummary("Books the library is short of, with suggested quantities");

        group.MapGet("/{id:guid}", (Guid id, PurchaseOrderService service, CancellationToken ct) => service.GetAsync(id, ct));

        group.MapPost("/{id:guid}/submit", (Guid id, PurchaseOrderService service, CancellationToken ct) => service.SubmitAsync(id, ct))
            .WithSummary("Send the order to the supplier");

        group.MapPost("/{id:guid}/receive", (Guid id, PurchaseOrderService service, CancellationToken ct) => service.ReceiveAsync(id, ct))
            .WithSummary("Mark the order as delivered; the copies are added to the catalog");

        group.MapPost("/{id:guid}/cancel", (Guid id, PurchaseOrderService service, CancellationToken ct) => service.CancelAsync(id, ct));

        return app;
    }
}
