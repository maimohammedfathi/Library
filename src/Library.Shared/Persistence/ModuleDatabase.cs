using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Library.Shared.Persistence;

public static class DatabaseProviders
{
    public const string SqlServer = "SqlServer";
    public const string Sqlite = "Sqlite";
}

/// <summary>Keeps track of every module's DbContext so the host can migrate them all on startup.</summary>
public sealed class ModuleDatabaseRegistry
{
    private readonly List<Type> _dbContextTypes = [];

    public IReadOnlyList<Type> DbContextTypes => _dbContextTypes;

    internal void Add(Type dbContextType) => _dbContextTypes.Add(dbContextType);
}

public static class ModuleDatabaseExtensions
{
    /// <summary>
    /// Registers a module's DbContext. Every module shares one physical database but owns its own schema
    /// and its own migrations history table, so modules never read each other's tables.
    /// </summary>
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services, IConfiguration configuration, string schema)
        where TContext : DbContext
    {
        var provider = configuration["Database:Provider"] ?? DatabaseProviders.SqlServer;
        var connectionString = configuration.GetConnectionString("Library")
            ?? throw new InvalidOperationException("Connection string 'Library' is not configured.");

        services.AddDbContext<TContext>(options =>
        {
            if (provider.Equals(DatabaseProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            {
                // SQLite has no schemas; it is only used by the integration tests.
                options.UseSqlite(connectionString);
                options.ConfigureWarnings(w => w.Ignore(
                    Microsoft.EntityFrameworkCore.Diagnostics.SqliteEventId.SchemaConfiguredWarning));
            }
            else
            {
                options.UseSqlServer(connectionString, sql =>
                {
                    sql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema);
                    sql.EnableRetryOnFailure();
                });
            }
        });

        GetOrAddRegistry(services).Add(typeof(TContext));
        services.AddHealthChecks().AddDbContextCheck<TContext>(typeof(TContext).Name, tags: ["ready"]);
        return services;
    }

    /// <summary>Applies migrations (SQL Server) or creates the tables (SQLite) for every registered module.</summary>
    public static async Task InitializeModuleDatabasesAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var registry = services.GetRequiredService<ModuleDatabaseRegistry>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ModuleDatabaseExtensions));
        var provider = configuration["Database:Provider"] ?? DatabaseProviders.SqlServer;
        var isSqlite = provider.Equals(DatabaseProviders.Sqlite, StringComparison.OrdinalIgnoreCase);

        if (!isSqlite && !configuration.GetValue("Database:MigrateOnStartup", false))
        {
            logger.LogInformation("Database:MigrateOnStartup is off; skipping migrations");
            return;
        }

        await using var scope = services.CreateAsyncScope();
        foreach (var contextType in registry.DbContextTypes)
        {
            var db = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
            if (isSqlite)
            {
                await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);
            }
            else
            {
                logger.LogInformation("Applying migrations for {DbContext}", contextType.Name);
                await db.Database.MigrateAsync(cancellationToken);
            }
        }
    }

    private static ModuleDatabaseRegistry GetOrAddRegistry(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(ModuleDatabaseRegistry))?.ImplementationInstance
            is ModuleDatabaseRegistry existing)
        {
            return existing;
        }

        var registry = new ModuleDatabaseRegistry();
        services.AddSingleton(registry);
        return registry;
    }
}
