using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Persistence;

/// <summary>Schema "lab": resources (US-11 Melih), lab_approvals and training_authorizations (US-06 Mürsel creates the tables, US-13/US-14 Melih), handover_codes (Final).</summary>
public sealed class LabDbContext(DbContextOptions<LabDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "lab";
    public override string Schema => SchemaName;

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // 1) Create the table in a new SQL file: Persistence/Sql/001_create_….sql (columns: database.md §2.3).
        // 2) Map your C# class here: modelBuilder.Entity<X>(e => { e.ToTable("x"); e.HasKey(x => x.Id); });
    }
}
