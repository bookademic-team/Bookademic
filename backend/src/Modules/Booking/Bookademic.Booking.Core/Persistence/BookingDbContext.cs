using Bookademic.Booking.Core.Domain;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Persistence;

public sealed class BookingDbContext(DbContextOptions<BookingDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "booking";
    public override string Schema => SchemaName;

    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();

    // Tables, constraints and indexes: Persistence/Sql/001_create_booking_tables.sql.
    // Here we only tell EF Core how the C# classes map to those tables.
    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Reservation>(e =>
        {
            e.ToTable("reservations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Kind).HasConversion<string>();      // 'LAB' / 'APPOINTMENT'
            e.Property(x => x.Status).HasConversion<string>();    // 'PENDING' …
            e.Property(x => x.Period).HasColumnType("tstzrange");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            // Optimistic concurrency (US-08): PostgreSQL's system column xmin changes on every UPDATE.
            // Two research assistants approving/rejecting the same request at once: the second UPDATE finds a
            // different xmin, EF throws DbUpdateConcurrencyException and BookingEngine returns 409.
            e.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
            e.Ignore(x => x.StartsAt);
            e.Ignore(x => x.EndsAt);
        });

        modelBuilder.Entity<StatusChange>(e =>
        {
            e.ToTable("status_changes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();          // GENERATED ALWAYS AS IDENTITY
            e.Property(x => x.FromStatus).HasConversion<string>();
            e.Property(x => x.ToStatus).HasConversion<string>();
            e.Property(x => x.ChangedAt).HasDefaultValueSql("now()");
        });
    }
}
