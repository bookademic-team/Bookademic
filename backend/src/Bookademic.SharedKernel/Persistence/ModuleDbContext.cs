using Microsoft.EntityFrameworkCore;

namespace Bookademic.SharedKernel.Persistence;

/// <summary>
/// Base class for the four module DbContexts. Each module owns exactly one PostgreSQL schema
/// (identity, booking, lab, office_hours) and never maps a table of another schema (ADR-0001).
/// The tables are created by the module's SQL files; this class only maps C# classes to them.
/// C# names become snake_case automatically (ResourceId → resource_id), so they match the SQL.
/// </summary>
public abstract class ModuleDbContext(DbContextOptions options) : DbContext(options)
{
    /// <summary>The schema this module owns, e.g. "booking".</summary>
    public abstract string Schema { get; }

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureModel(modelBuilder);
        modelBuilder.UseSnakeCaseNames();
    }

    /// <summary>Configure this module's entities here (instead of OnModelCreating).</summary>
    protected abstract void ConfigureModel(ModelBuilder modelBuilder);
}

/// <summary>Registered once per module so startup can apply its SQL files and the unit of work can enlist it.</summary>
public sealed record ModuleDbContextRegistration(Type ContextType, string Schema);
