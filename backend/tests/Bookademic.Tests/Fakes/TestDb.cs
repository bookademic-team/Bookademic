using Microsoft.EntityFrameworkCore;

namespace Bookademic.Tests.Fakes;

/// <summary>
/// A fresh in-memory DbContext per test for the module services. PostgreSQL-only parts (advisory locks,
/// EXCLUDE/UNIQUE constraints, tstzrange operators) are covered by the integration tests.
/// </summary>
internal static class TestDb
{
    public static TContext Create<TContext>(Func<DbContextOptions<TContext>, TContext> factory) where TContext : DbContext =>
        factory(new DbContextOptionsBuilder<TContext>()
            .UseInMemoryDatabase($"{typeof(TContext).Name}-{Guid.NewGuid()}")
            .Options);
}
