using Bookademic.OfficeHours.Domain;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Persistence;

/// <summary>Schema "office_hours": office_hour_schedules and slots (US-17 Emir), appointments (US-18 Emir).</summary>
public sealed class OfficeHoursDbContext(DbContextOptions<OfficeHoursDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "office_hours";
    public override string Schema => SchemaName;

    public DbSet<OfficeHourSchedule> Schedules => Set<OfficeHourSchedule>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // Tables: Persistence/Sql/001_… (US-17) and 002_… (US-18). Here only the C# → table mapping.
        modelBuilder.Entity<OfficeHourSchedule>(e =>
        {
            e.ToTable("office_hour_schedules");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Type).HasConversion<string>();       // 'OFFICE_HOUR' / 'SUPPORT' / 'TRAINING'
            e.Property(x => x.DayOfWeek).HasConversion<string>();  // 'MONDAY' …
        });

        modelBuilder.Entity<Slot>(e =>
        {
            e.ToTable("slots");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Type).HasConversion<string>();
            e.HasOne<OfficeHourSchedule>().WithMany().HasForeignKey(x => x.ScheduleId);
        });

        // Table: Persistence/Sql/002_create_appointments.sql (US-18).
        modelBuilder.Entity<Appointment>(e =>
        {
            e.ToTable("appointments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();          // = booking.reservations.id
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne<Slot>().WithMany().HasForeignKey(x => x.SlotId);
        });
    }
}
