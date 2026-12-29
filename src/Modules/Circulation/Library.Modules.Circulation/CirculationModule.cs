using Library.Modules.Circulation.Application;
using Library.Modules.Circulation.Domain;
using Library.Modules.Circulation.Infrastructure;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Library.Modules.Circulation;

public static class CirculationModule
{
    public const string Schema = "circulation";

    public static IServiceCollection AddCirculationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CirculationDbContext>(configuration, Schema);

        services.AddOptions<CirculationOptions>()
            .Bind(configuration.GetSection(CirculationOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ILoanPolicy, StudentLoanPolicy>();
        services.AddSingleton<ILoanPolicy, RegularLoanPolicy>();
        services.AddSingleton<ILoanPolicy, PremiumLoanPolicy>();
        services.AddSingleton<LoanPolicyResolver>();
        services.AddSingleton<IFineCalculator, DailyFineCalculator>();
        services.AddScoped<LoanService>();
        return services;
    }

    public static IEndpointRouteBuilder MapCirculationModule(this IEndpointRouteBuilder app)
    {
        var loans = app.MapGroup("/api/loans").WithTags("Circulation");

        loans.MapPost("/", async (BorrowRequest request, LoanService service, CancellationToken ct) =>
        {
            var loan = await service.BorrowAsync(request, ct);
            return Results.Created($"/api/loans/{loan.Id}", loan);
        }).WithSummary("Lend a copy to a member");

        loans.MapGet("/", (LoanFilter? status, Guid? memberId, LoanService service, CancellationToken ct)
            => service.ListAsync(status, memberId, ct))
            .WithSummary("List loans: Active, Overdue, Returned or Lost");

        loans.MapGet("/{id:guid}", (Guid id, LoanService service, CancellationToken ct) => service.GetAsync(id, ct));

        loans.MapPost("/{id:guid}/return", (Guid id, ReturnRequest request, LoanService service, CancellationToken ct)
            => service.ReturnAsync(id, request, ct))
            .WithSummary("Return a copy; a late fine is calculated automatically");

        loans.MapPost("/{id:guid}/renew", (Guid id, LoanService service, CancellationToken ct) => service.RenewAsync(id, ct));

        loans.MapPost("/{id:guid}/lost", (Guid id, ReportLostRequest request, LoanService service, CancellationToken ct)
            => service.ReportLostAsync(id, request, ct));

        loans.MapPost("/{id:guid}/pay-fine", (Guid id, LoanService service, CancellationToken ct) => service.PayFineAsync(id, ct));

        app.MapGet("/api/members/{memberId:guid}/loans", (Guid memberId, LoanService service, CancellationToken ct)
            => service.GetMemberLoansAsync(memberId, ct))
            .WithTags("Circulation")
            .WithSummary("A member's borrowing history and outstanding fines");

        return app;
    }
}
