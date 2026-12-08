using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Identity.Persistence;

/// <summary>Schema "identity": users (US-01), notifications (US-04), audit_log (US-03, Final). Owner: Mehmet.</summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "identity";
    public override string Schema => SchemaName;

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // 1) Create the table in a new SQL file: Persistence/Sql/001_create_….sql (columns: database.md §2.1).
        // 2) Map your C# class here: modelBuilder.Entity<X>(e => { e.ToTable("x"); e.HasKey(x => x.Id); });
        // email is citext: modelBuilder.HasPostgresExtension("citext").
    }
}
