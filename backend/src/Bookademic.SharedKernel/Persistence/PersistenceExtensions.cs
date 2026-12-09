using System.Data.Common;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.SharedKernel.Persistence;

public static class PersistenceExtensions
{
    /// <summary>
    /// One NpgsqlDataSource for the app and ONE connection per request scope, shared by all module
    /// DbContexts. This is what lets M4 and M2 write in the same transaction (ADR-0004).
    /// </summary>
    public static IServiceCollection AddBookademicPersistence(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var cs = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")
                     ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");
            return NpgsqlDataSource.Create(cs);
        });
        services.AddScoped<DbConnection>(sp => sp.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        services.AddScoped<EventPublisher>();
        services.AddScoped<IEventPublisher>(sp => sp.GetRequiredService<EventPublisher>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }

    /// <summary>
    /// Registers a module DbContext on the shared connection. The tables themselves come from the
    /// module's SQL files (Persistence/Sql/*.sql), applied by <see cref="SqlScriptRunner"/>; EF Core only
    /// maps C# classes to those tables and translates LINQ queries.
    /// </summary>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, options) => options.UseNpgsql(sp.GetRequiredService<DbConnection>()));
        services.AddSingleton(new ModuleDbContextRegistration(typeof(TContext), schema));
        return services;
    }
}
