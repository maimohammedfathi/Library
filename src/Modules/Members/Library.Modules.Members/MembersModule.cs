using Library.Modules.Members.Application;
using Library.Modules.Members.Contracts;
using Library.Modules.Members.Infrastructure;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Modules.Members;

public static class MembersModule
{
    public const string Schema = "members";

    public static IServiceCollection AddMembersModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<MembersDbContext>(configuration, Schema);
        services.AddScoped<MembersService>();
        services.AddScoped<IMembersModuleApi, MembersModuleApi>();
        return services;
    }

    public static IEndpointRouteBuilder MapMembersModule(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/members").WithTags("Members");

        group.MapPost("/", async (RegisterMemberRequest request, MembersService service, CancellationToken ct) =>
        {
            var member = await service.RegisterAsync(request, ct);
            return Results.Created($"/api/members/{member.Id}", member);
        }).WithSummary("Register a new library member");

        group.MapGet("/", (string? search, MemberStatus? status, MembersService service, CancellationToken ct)
            => service.SearchAsync(search, status, ct))
            .WithSummary("Search members by name, email or membership number");

        group.MapGet("/{id:guid}", (Guid id, MembersService service, CancellationToken ct)
            => service.GetAsync(id, ct));

        group.MapPost("/{id:guid}/suspend", (Guid id, SuspendMemberRequest request, MembersService service, CancellationToken ct)
            => service.SuspendAsync(id, request, ct));

        group.MapPost("/{id:guid}/reactivate", (Guid id, MembersService service, CancellationToken ct)
            => service.ReactivateAsync(id, ct));

        group.MapPost("/{id:guid}/renew", (Guid id, MembersService service, CancellationToken ct)
            => service.RenewMembershipAsync(id, ct))
            .WithSummary("Extend the membership by one year");

        group.MapPut("/{id:guid}/type", (Guid id, ChangeMembershipTypeRequest request, MembersService service, CancellationToken ct)
            => service.ChangeTypeAsync(id, request, ct));

        return app;
    }
}
