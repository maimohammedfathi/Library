using System.Text.Json.Serialization;
using Library.Api;
using Library.Modules.Acquisitions;
using Library.Modules.Catalog;
using Library.Modules.Circulation;
using Library.Modules.Members;
using Library.Modules.Staff;
using Library.Shared;
using Library.Shared.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSharedKernel();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<LibraryExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

// Each module registers itself; the host knows nothing about their internals.
builder.Services
    .AddStaffModule(builder.Configuration)
    .AddMembersModule(builder.Configuration)
    .AddCatalogModule(builder.Configuration)
    .AddCirculationModule(builder.Configuration)
    .AddAcquisitionsModule(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapScalarApiReference(options => options.WithTitle("Library API"));
app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();

// Liveness: the process is up. Readiness: every module's database is reachable (used by Docker/Kubernetes).
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapStaffModule();
app.MapMembersModule();
app.MapCatalogModule();
app.MapCirculationModule();
app.MapAcquisitionsModule();

await app.Services.InitializeModuleDatabasesAsync();
await app.RunAsync();

/// <summary>Exposed so the integration tests can start the API in memory.</summary>
public partial class Program;
