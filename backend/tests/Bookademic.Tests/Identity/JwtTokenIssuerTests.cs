using System.Text;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Bookademic.Tests.Identity;

/// <summary>ADR-0002 §1: HS256, iss/aud, 60 minutes, claims sub/email/name/role/jti.</summary>
public class JwtTokenIssuerTests
{
    private const string Key = "unit-test-signing-key-0123456789abcdef";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    private static JwtTokenIssuer Issuer(string? key = Key) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = key }).Build(),
            new FakeTimeProvider(Now));

    private static readonly User Student =
        User.RegisterStudent("ayse@ankarabilim.edu.tr", "Ayşe Yılmaz", Now);

    private static TokenValidationParameters Validation(DateTime now) => new()
    {
        ValidIssuer = "bookademic-api",
        ValidAudience = "bookademic-web",
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        LifetimeValidator = (nbf, exp, _, _) => nbf <= now && now < exp
    };

    [Fact]
    public async Task The_token_is_valid_for_the_hosts_settings_and_carries_the_ADR_claims()
    {
        var response = Issuer().Issue(Student);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(response.AccessToken, Validation(Now.UtcDateTime.AddMinutes(1)));

        result.IsValid.ShouldBeTrue(result.Exception?.Message);
        result.Claims["sub"].ShouldBe(Student.Id.ToString());
        result.Claims["email"].ShouldBe("ayse@ankarabilim.edu.tr");
        result.Claims["name"].ShouldBe("Ayşe Yılmaz");
        result.Claims["role"].ShouldBe("STUDENT");
        result.Claims.ShouldContainKey("jti");
        new JsonWebToken(response.AccessToken).Alg.ShouldBe("HS256");
    }

    [Fact]
    public void The_response_matches_TokenResponse()
    {
        var response = Issuer().Issue(Student);

        response.TokenType.ShouldBe("Bearer");
        response.ExpiresIn.ShouldBe(3600);
        response.User.Id.ShouldBe(Student.Id);
        response.User.Role.ShouldBe("STUDENT");
    }

    [Fact]
    public void The_token_expires_after_60_minutes()
    {
        var token = new JsonWebToken(Issuer().Issue(Student).AccessToken);

        (token.ValidTo - token.IssuedAt).ShouldBe(TimeSpan.FromMinutes(60));
        token.IssuedAt.ShouldBe(Now.UtcDateTime);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var other = new JwtTokenIssuer(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = "another-signing-key-0123456789abcdefgh" }).Build(),
            new FakeTimeProvider(Now));

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(other.Issue(Student).AccessToken, Validation(Now.UtcDateTime));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Two_tokens_have_different_ids() =>
        new JsonWebToken(Issuer().Issue(Student).AccessToken).Id
            .ShouldNotBe(new JsonWebToken(Issuer().Issue(Student).AccessToken).Id);

    [Fact]
    public void A_missing_signing_key_fails_early() =>
        Should.Throw<InvalidOperationException>(() => Issuer(null));
}
