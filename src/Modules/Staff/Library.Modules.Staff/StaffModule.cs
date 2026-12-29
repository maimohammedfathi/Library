using Library.Modules.Staff.Application;
using Library.Modules.Staff.Contracts;
using Library.Modules.Staff.Infrastructure;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Modules.Staff;

/// <summary>The only public type of the module: registers its services and maps its endpoints.</summary>
public static class StaffModule
{
    public const string Schema = "staff";

    public static IServiceCollection AddStaffModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<StaffDbContext>(configuration, Schema);
        services.AddScoped<StaffService>();
        services.AddScoped<IStaffModuleApi, StaffModuleApi>();
        return services;
    }

    public static IEndpointRouteBuilder MapStaffModule(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/staff").WithTags("Staff");

        group.MapPost("/", async (HireStaffRequest request, StaffService service, CancellationToken ct) =>
        {
            var staff = await service.HireAsync(request, ct);
            return Results.Created($"/api/staff/{staff.Id}", staff);
        }).WithSummary("Hire a staff member (Director, SectionSupervisor or Librarian)");

        group.MapGet("/", (StaffRole? role, bool? includeInactive, StaffService service, CancellationToken ct)
            => service.ListAsync(role, includeInactive ?? false, ct))
            .WithSummary("List staff, optionally filtered by role");

        group.MapGet("/{id:guid}", (Guid id, StaffService service, CancellationToken ct)
            => service.GetAsync(id, ct));

        group.MapPut("/{id:guid}/role", (Guid id, ChangeRoleRequest request, StaffService service, CancellationToken ct)
            => service.ChangeRoleAsync(id, request, ct))
            .WithSummary("Promote or change the role of a staff member");

        group.MapPost("/{id:guid}/deactivate", (Guid id, StaffService service, CancellationToken ct)
            => service.DeactivateAsync(id, ct));

        return app;
    }
}
