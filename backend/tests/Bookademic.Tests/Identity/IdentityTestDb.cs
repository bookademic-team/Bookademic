using Bookademic.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Tests.Identity;

/// <summary>A fresh in-memory IdentityDbContext per test. The real citext/UNIQUE rules are covered by the integration tests.</summary>
internal static class IdentityTestDb
{
    public static IdentityDbContext Create() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase($"identity-{Guid.NewGuid()}")
            .Options);
}
