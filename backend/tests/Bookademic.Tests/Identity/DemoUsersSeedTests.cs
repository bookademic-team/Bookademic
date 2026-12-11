using System.Text.RegularExpressions;
using Bookademic.Identity;
using Bookademic.Identity.Domain;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;

namespace Bookademic.Tests.Identity;

/// <summary>The demo users of Persistence/Seed/001_demo_users.sql can really log in, and every role has one.</summary>
public class DemoUsersSeedTests
{
    private static readonly string Sql = SqlScriptRunner.ReadScript(
        typeof(IdentityModule).Assembly, "001_demo_users.sql", SqlScriptRunner.SeedFolder);

    [Fact]
    public void Every_role_has_a_demo_user()
    {
        foreach (var role in Roles.All)
            Sql.ShouldContain($"'{role}')");
    }

    [Fact]
    public void The_seed_is_idempotent() => Sql.ShouldContain("ON CONFLICT (id) DO NOTHING");

    [Fact]
    public void The_demo_password_matches_the_stored_hash()
    {
        var hashes = Regex.Matches(Sql, "'(AQAAAA[^']+)'").Select(m => m.Groups[1].Value).Distinct().ToList();

        hashes.ShouldNotBeEmpty();
        foreach (var hash in hashes)
            new PasswordHasher<User>().VerifyHashedPassword(null!, hash, "Demo1234!")
                .ShouldNotBe(PasswordVerificationResult.Failed);
    }
}
