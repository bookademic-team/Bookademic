using Bookademic.Lab.Domain;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Persistence;

/// <summary>Schema "lab": resources (US-11 Melih), lab_approvals and training_authorizations (US-06 Mürsel creates the tables, US-13/US-14 Melih), handover_codes (Final).</summary>
public sealed class LabDbContext(DbContextOptions<LabDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "lab";
    public override string Schema => SchemaName;

    public DbSet<Resource> Resources => Set<Resource>();

    // Tables, constraints and indexes: Persistence/Sql/*.sql. Here we only map the C# classes to them.
    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // US-11: Persistence/Sql/001_create_resources.sql
        modelBuilder.Entity<Resource>(e =>
        {
            e.ToTable("resources");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Type).HasConversion<string>();      // 'DEVICE' / 'ROOM'
            e.Property(x => x.Status).HasConversion<string>();    // 'AVAILABLE' / 'MAINTENANCE'
        });
    }
}
