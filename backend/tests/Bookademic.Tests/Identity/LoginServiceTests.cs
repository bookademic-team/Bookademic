using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>US-02 acceptance criteria on the service (FR-M1-03, FR-M1-04).</summary>
public class LoginServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private readonly PasswordHasher<User> _hasher = new();

    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection([new KeyValuePair<string, string?>("Jwt:SigningKey", "unit-test-signing-key-0123456789abcdef")])
        .Build();

    private LoginService Service(IdentityDbContext db) =>
        new(db, _hasher, new JwtTokenIssuer(Config, new FakeTimeProvider(Now)));

    private async Task<User> AddStudentAsync(IdentityDbContext db, string password = "CorrectHorse42!")
    {
        var user = User.RegisterStudent("ayse@ankarabilim.edu.tr", "Ayşe Yılmaz", Now);
        user.SetPasswordHash(_hasher.HashPassword(user, password));
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Valid_credentials_return_a_bearer_token_and_the_user()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddStudentAsync(db);

        var response = await Service(db).LoginAsync(new LoginRequest("ayse@ankarabilim.edu.tr", "CorrectHorse42!"), CancellationToken.None);

        response.TokenType.ShouldBe("Bearer");
        response.AccessToken.ShouldNotBeNullOrWhiteSpace();
        response.User.ShouldBe(UserDto.From(user));
    }

    [Fact]
    public async Task The_email_is_matched_case_insensitively()
    {
        await using var db = IdentityTestDb.Create();
        await AddStudentAsync(db);

        var response = await Service(db).LoginAsync(new LoginRequest(" AYSE@ankarabilim.edu.tr ", "CorrectHorse42!"), CancellationToken.None);

        response.User.Email.ShouldBe("ayse@ankarabilim.edu.tr");
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_401()
    {
        await using var db = IdentityTestDb.Create();
        await AddStudentAsync(db);
        var service = Service(db);

        var wrongPassword = await Should.ThrowAsync<DomainException>(() =>
            service.LoginAsync(new LoginRequest("ayse@ankarabilim.edu.tr", "wrong-password"), CancellationToken.None));
        var unknownEmail = await Should.ThrowAsync<DomainException>(() =>
            service.LoginAsync(new LoginRequest("nobody@ankarabilim.edu.tr", "CorrectHorse42!"), CancellationToken.None));

        wrongPassword.Status.ShouldBe(401);
        wrongPassword.Code.ShouldBe(ErrorCodes.Unauthorized);
        (unknownEmail.Status, unknownEmail.Code, unknownEmail.Detail)
            .ShouldBe((wrongPassword.Status, wrongPassword.Code, wrongPassword.Detail));
    }

    [Fact]
    public async Task GetCurrent_returns_the_callers_user()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddStudentAsync(db);

        var me = await Service(db).GetCurrentAsync(user.Id, CancellationToken.None);

        me.ShouldBe(UserDto.From(user));
    }

    [Fact]
    public async Task GetCurrent_for_a_user_that_no_longer_exists_is_401()
    {
        await using var db = IdentityTestDb.Create();

        var e = await Should.ThrowAsync<DomainException>(() => Service(db).GetCurrentAsync(Guid.NewGuid(), CancellationToken.None));

        e.Status.ShouldBe(401);
        e.Code.ShouldBe(ErrorCodes.Unauthorized);
    }
}
