using Bookademic.Lab.Domain;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Persistence;

/// <summary>Schema "lab": resources (US-11 Melih), lab_approvals and training_authorizations (US-06 Mürsel creates the tables, US-13/US-14 Melih), handover_codes (US-15 Mirac).</summary>
public sealed class LabDbContext(DbContextOptions<LabDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "lab";
    public override string Schema => SchemaName;

    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<LabApproval> LabApprovals => Set<LabApproval>();
    public DbSet<TrainingAuthorization> TrainingAuthorizations => Set<TrainingAuthorization>();
    public DbSet<HandoverCode> HandoverCodes => Set<HandoverCode>();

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

        // US-06: Persistence/Sql/002_create_lab_approvals_and_training_authorizations.sql
        modelBuilder.Entity<LabApproval>(e =>
        {
            e.ToTable("lab_approvals");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        modelBuilder.Entity<TrainingAuthorization>(e =>
        {
            e.ToTable("training_authorizations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        // US-15: Persistence/Sql/003_create_handover_codes.sql
        modelBuilder.Entity<HandoverCode>(e =>
        {
            e.ToTable("handover_codes");
            e.HasKey(x => x.ReservationId);
            e.Property(x => x.ReservationId).ValueGeneratedNever();
        });
    }
}
