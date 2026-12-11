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
    }
}
