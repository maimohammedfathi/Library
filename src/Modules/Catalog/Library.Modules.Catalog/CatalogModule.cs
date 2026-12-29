using Library.Modules.Acquisitions.Contracts;
using Library.Modules.Catalog.Application;
using Library.Modules.Catalog.Contracts;
using Library.Modules.Catalog.Infrastructure;
using Library.Shared.Events;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Modules.Catalog;

public static class CatalogModule
{
    public const string Schema = "catalog";

    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(configuration, Schema);
        services.AddScoped<SectionService>();
        services.AddScoped<BookService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<ICatalogModuleApi, CatalogModuleApi>();
        services.AddScoped<IIntegrationEventHandler<PurchaseOrderReceivedIntegrationEvent>, PurchaseOrderReceivedHandler>();
        return services;
    }

    public static IEndpointRouteBuilder MapCatalogModule(this IEndpointRouteBuilder app)
    {
        MapSections(app.MapGroup("/api/sections").WithTags("Catalog - Sections"));
        MapBooks(app.MapGroup("/api/books").WithTags("Catalog - Books"));
        MapCopies(app.MapGroup("/api/copies").WithTags("Catalog - Copies"));
        MapInventory(app.MapGroup("/api/inventory").WithTags("Catalog - Inventory"));
        return app;
    }

    private static void MapSections(RouteGroupBuilder group)
    {
        group.MapPost("/", async (CreateSectionRequest request, SectionService service, CancellationToken ct) =>
        {
            var section = await service.CreateAsync(request, ct);
            return Results.Created($"/api/sections/{section.Id}", section);
        });

        group.MapGet("/", (SectionService service, CancellationToken ct) => service.ListAsync(ct))
            .WithSummary("List sections with their supervisor and number of titles");

        group.MapGet("/{id:guid}", (Guid id, SectionService service, CancellationToken ct) => service.GetAsync(id, ct));

        group.MapPut("/{id:guid}/supervisor", (Guid id, AssignSupervisorRequest request, SectionService service, CancellationToken ct)
            => service.AssignSupervisorAsync(id, request, ct))
            .WithSummary("Make a Director or SectionSupervisor the head of this section");

        group.MapDelete("/{id:guid}/supervisor", (Guid id, SectionService service, CancellationToken ct)
            => service.RemoveSupervisorAsync(id, ct));
    }

    private static void MapBooks(RouteGroupBuilder group)
    {
        group.MapPost("/", async (AddBookRequest request, BookService service, CancellationToken ct) =>
        {
            var book = await service.AddAsync(request, ct);
            return Results.Created($"/api/books/{book.Id}", book);
        }).WithSummary("Add a title to the catalog, optionally with initial copies");

        group.MapGet("/", (string? search, Guid? sectionId, BookService service, CancellationToken ct)
            => service.SearchAsync(search, sectionId, ct));

        group.MapGet("/{id:guid}", (Guid id, BookService service, CancellationToken ct) => service.GetAsync(id, ct));

        group.MapPost("/{id:guid}/copies", (Guid id, AddCopiesRequest request, BookService service, CancellationToken ct)
            => service.AddCopiesAsync(id, request, ct))
            .WithSummary("Add copies outside a purchase order (donations, transfers)");

        group.MapPut("/{id:guid}/minimum-copies", (Guid id, SetMinimumCopiesRequest request, BookService service, CancellationToken ct)
            => service.SetMinimumCopiesAsync(id, request, ct));
    }

    private static void MapCopies(RouteGroupBuilder group)
    {
        group.MapGet("/{id:guid}", (Guid id, BookService service, CancellationToken ct) => service.GetCopyAsync(id, ct));

        group.MapPut("/{id:guid}/status", (Guid id, ChangeCopyStatusRequest request, BookService service, CancellationToken ct)
            => service.ChangeCopyStatusAsync(id, request, ct))
            .WithSummary("Mark a copy as damaged, lost, withdrawn or available again");
    }

    private static void MapInventory(RouteGroupBuilder group)
    {
        group.MapGet("/", (Guid? sectionId, bool? onlyShortages, InventoryService service, CancellationToken ct)
            => service.GetInventoryAsync(sectionId, onlyShortages ?? false, ct))
            .WithSummary("Stock per title: available, borrowed, damaged, lost and how many are missing");

        group.MapGet("/summary", (InventoryService service, CancellationToken ct) => service.GetSummaryAsync(ct))
            .WithSummary("Stock totals per section");
    }
}
