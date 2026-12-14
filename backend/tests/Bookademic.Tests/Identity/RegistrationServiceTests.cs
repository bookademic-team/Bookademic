using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>US-01 acceptance criteria on the service (FR-M1-01, FR-M1-02).</summary>
public class RegistrationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private readonly PasswordHasher<User> _hasher = new();

    private RegistrationService Service(Bookademic.Identity.Persistence.IdentityDbContext db) =>
        new(db,
            new EmailDomainPolicy(Options.Create(new RegistrationOptions { AllowedEmailDomains = ["ankarabilim.edu.tr"] })),
            _hasher,
            new FakeTimeProvider(Now));

    private static RegisterRequest Request(string email = "ayse.yilmaz@ankarabilim.edu.tr") =>
        new(email, "CorrectHorse42!", "  Ayşe Yılmaz ");

    [Fact]
    public async Task A_school_address_creates_a_student()
    {
        await using var db = IdentityTestDb.Create();

        var dto = await Service(db).RegisterAsync(Request(), CancellationToken.None);

        dto.Role.ShouldBe(Roles.Student);
        dto.Email.ShouldBe("ayse.yilmaz@ankarabilim.edu.tr");
        dto.FullName.ShouldBe("Ayşe Yılmaz");
        var saved = await db.Users.SingleAsync();
        saved.Id.ShouldBe(dto.Id);
        saved.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task The_password_is_stored_only_as_a_hash()
    {
        await using var db = IdentityTestDb.Create();

        await Service(db).RegisterAsync(Request(), CancellationToken.None);

        var saved = await db.Users.SingleAsync();
        saved.PasswordHash.ShouldNotContain("CorrectHorse42!");
        _hasher.VerifyHashedPassword(saved, saved.PasswordHash, "CorrectHorse42!")
            .ShouldBe(PasswordVerificationResult.Success);
    }

    [Fact]
    public async Task An_address_outside_the_school_domain_is_400_EMAIL_DOMAIN_NOT_ALLOWED()
    {
        await using var db = IdentityTestDb.Create();

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).RegisterAsync(Request("ayse@gmail.com"), CancellationToken.None));

        e.Status.ShouldBe(400);
        e.Code.ShouldBe(ErrorCodes.EmailDomainNotAllowed);
        (await db.Users.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task The_same_address_again_is_409_EMAIL_ALREADY_REGISTERED_even_in_other_case()
    {
        await using var db = IdentityTestDb.Create();
        await Service(db).RegisterAsync(Request(), CancellationToken.None);

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).RegisterAsync(Request(" Ayse.Yilmaz@ANKARABILIM.edu.tr"), CancellationToken.None));

        e.Status.ShouldBe(409);
        e.Code.ShouldBe(ErrorCodes.EmailAlreadyRegistered);
        (await db.Users.CountAsync()).ShouldBe(1);
    }

    [Theory]
    [InlineData("A ")]
    [InlineData(" A")]
    [InlineData("   ")]
    public async Task A_name_that_is_too_short_once_trimmed_is_400_VALIDATION_ERROR(string fullName)
    {
        await using var db = IdentityTestDb.Create();

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).RegisterAsync(Request() with { FullName = fullName }, CancellationToken.None));

        e.Status.ShouldBe(400);
        e.Code.ShouldBe(ErrorCodes.ValidationError);
        (await db.Users.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public void UserDto_never_carries_the_password_hash() =>
        typeof(UserDto).GetProperties().Select(p => p.Name).ShouldBe(["Id", "Email", "FullName", "Role"]);
}
