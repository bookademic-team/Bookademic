using Bookademic.Identity.Domain;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Identity.Persistence;

/// <summary>Schema "identity": users (US-01), notifications (US-04), audit_log (US-03, Final). Owner: Mehmet.</summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "identity";
    public override string Schema => SchemaName;

    public DbSet<User> Users => Set<User>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLog => Set<AuditLog>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        // Tables come from Persistence/Sql/*.sql; this only maps the C# classes to them.

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(u => u.Id);
            // Stored in lower case; uniqueness is the index uq_users_email on lower(email) in the SQL file.
            e.Property(u => u.Email).HasMaxLength(254).IsRequired();
            e.Property(u => u.FullName).HasMaxLength(100).IsRequired();
            e.Property(u => u.PasswordHash).IsRequired();
            e.Property(u => u.Role).HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(n => n.Id);
            e.Property(n => n.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
            e.Property(n => n.Message).HasMaxLength(Notification.MaxMessageLength).IsRequired();
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_log");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedOnAdd();          // GENERATED ALWAYS AS IDENTITY
            e.Property(a => a.Action).HasMaxLength(30).IsRequired();
            e.Property(a => a.OldValue).HasMaxLength(50);
            e.Property(a => a.NewValue).HasMaxLength(50);
        });
    }
}
