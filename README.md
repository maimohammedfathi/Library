# Library API

[![CI](https://github.com/maimohammedfathi/Library/actions/workflows/ci.yml/badge.svg)](https://github.com/maimohammedfathi/Library/actions/workflows/ci.yml)

A library management REST API built with .NET 10 as a **modular monolith**. It covers the catalog, lending and returns, fines, purchasing, members and staff.

The app is deployed as one unit, but each business area is a separate module with its own database schema and a small public contract. Architecture tests fail the build if one module reaches into another's internals.

**Stack:** .NET 10, ASP.NET Core Minimal APIs, EF Core, SQL Server, xUnit, Docker, GitHub Actions

## Quick start

You only need Docker.

```bash
git clone https://github.com/maimohammedfathi/Library.git
cd Library
docker compose up --build -d
```

Then open http://localhost:8080/scalar/v1 to browse and try the endpoints. The database is created and migrated on startup.

To load demo data (staff, sections, books, members, loans and a purchase order), run this in PowerShell:

```powershell
./scripts/seed.ps1 -BaseUrl http://localhost:8080
```

To stop the app, run `docker compose down`. Your data is kept in a Docker volume; add `-v` to delete it too.

## Modules

| Module | Responsibility | Schema |
|---|---|---|
| **Staff** | Directors, section supervisors and librarians | `staff` |
| **Members** | Registration, membership plans, suspension and renewal | `members` |
| **Catalog** | Sections, books, physical copies, inventory and shortages | `catalog` |
| **Circulation** | Borrowing, returns, renewals, lost copies and fines | `circulation` |
| **Acquisitions** | Purchase orders and suggestions based on shortages | `acquisitions` |

### Example business rules

| Plan | Books at a time | Loan period | Renewals |
|---|---|---|---|
| Student | 3 | 14 days | 1 |
| Regular | 5 | 14 days | 2 |
| Premium | 10 | 21 days | 3 |

- Late returns and lost copies are charged automatically. Members who owe more than a set limit cannot borrow. The amounts are configurable.
- Suspended members cannot borrow.
- Only a director or section supervisor can head a section or create a purchase order.
- Receiving a purchase order adds the new copies to the catalog.

## Architecture

```
src/
  Library.Api/                          Host: wires up modules, error handling, health checks, OpenAPI
  Library.Shared/                       Shared kernel: exceptions, guards, event bus, persistence helpers
  Modules/<Name>/
    Library.Modules.<Name>.Contracts/   The only part other modules may reference
    Library.Modules.<Name>/
      Domain/                           Entities and business rules
      Application/                      Use cases and DTOs
      Infrastructure/                   DbContext and migrations
tests/
  Library.ArchitectureTests/            Enforces the module boundaries
  Library.IntegrationTests/             End-to-end scenarios over HTTP
```

- **Boundaries:** a module may reference only another module's `Contracts` project. Everything else is `internal`.
- **Data ownership:** each module has its own `DbContext`, schema and migrations. There are no foreign keys between modules, only IDs.
- **Communication:** modules call each other through interfaces such as `ICatalogModuleApi`, or publish integration events through an in-process event bus.

### Patterns used

| Pattern | Where |
|---|---|
| Rich domain model | `Loan`, `Book` and `PurchaseOrder` protect their own rules |
| Strategy | `ILoanPolicy`, one implementation per membership plan |
| State machine | `PurchaseOrder`: Draft, Ordered, Received or Cancelled |
| Facade | `ICatalogModuleApi`, `IMembersModuleApi`, `IStaffModuleApi` |
| Observer | `IEventBus` and `IIntegrationEventHandler<T>` |
| Compensating action | If saving a loan fails, the copy is made available again |

## Testing

Requires the .NET 10 SDK.

```bash
dotnet test --solution Library.sln
```

The tests run the real API in memory with SQLite, so they need neither Docker nor SQL Server. A fake clock lets them move forward in time to check overdue loans and fines.

## DevOps

- **Docker:** a multi-stage build produces a runtime image without the SDK that runs as a non-root user.
- **Docker Compose:** runs the API with SQL Server. The API waits until the database passes its health check.
- **Health checks:** `/health/live` shows that the process is running; `/health/ready` also checks the databases.
- **CI (GitHub Actions):** every push to `main` and every pull request goes through these steps:
  1. Build, with warnings treated as errors
  2. Run the architecture and integration tests
  3. Check that the EF Core migrations match the model
  4. Start the full stack with Docker Compose and smoke-test it
  5. On `main` only, push the image to GitHub Container Registry

## Local development

Requires the .NET 10 SDK and a local SQL Server with Windows authentication. The connection string is in `src/Library.Api/appsettings.Development.json`.

```bash
dotnet run --project src/Library.Api
```

The API docs are then at http://localhost:5080/scalar/v1.

The password in `docker-compose.yml` is a default for local use only. Set the `MSSQL_SA_PASSWORD` environment variable to override it.

## Known limitations and next steps

- **No authentication yet:** the API should not be exposed publicly as it is. JWT authentication is planned, and would replace the `staffId` sent in request bodies.
- **Events are in-process:** an event can be lost if the app crashes right after saving. An outbox table would fix this.
- **Also planned:** Kubernetes manifests, and OpenTelemetry with Prometheus and Grafana.
