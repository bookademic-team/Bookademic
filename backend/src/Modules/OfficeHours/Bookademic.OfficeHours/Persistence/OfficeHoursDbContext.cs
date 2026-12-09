using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Persistence;

/// <summary>Schema "office_hours": office_hour_schedules and slots (US-17 Emir), appointments (US-18 Emir).</summary>
public sealed class OfficeHoursDbContext(DbContextOptions<OfficeHoursDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "office_hours";
    public override string Schema => SchemaName;

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // 1) Create the table in a new SQL file: Persistence/Sql/001_create_….sql (columns: database.md §2.4).
        // 2) Map your C# class here: modelBuilder.Entity<X>(e => { e.ToTable("x"); e.HasKey(x => x.Id); });
    }
}
