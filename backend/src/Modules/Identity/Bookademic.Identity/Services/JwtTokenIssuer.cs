using System.Text;
using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Bookademic.Identity.Services;

/// <summary>
/// US-02: issues the access token exactly as ADR-0002 §1 says. The API host validates it (AuthSetup),
/// so issuer, audience, algorithm and claim names must match it; the integration tests check that.
/// </summary>
public sealed class JwtTokenIssuer
{
    public const string Issuer = "bookademic-api";
    public const string Audience = "bookademic-web";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    private readonly SigningCredentials _credentials;
    private readonly TimeProvider _clock;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenIssuer(IConfiguration configuration, TimeProvider clock)
    {
        // Same key as validation (Jwt:SigningKey / env Jwt__SigningKey). The host refuses to start
        // with a key shorter than 32 bytes, so it is not checked again here.
        var key = configuration["Jwt:SigningKey"]
                  ?? throw new InvalidOperationException("Jwt:SigningKey is not set (ADR-0002).");
        _credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        _clock = clock;
    }

    public TokenResponse Issue(User user)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(Lifetime),
            SigningCredentials = _credentials,
            // ADR-0002 §1: sub, email, name, role, jti (+ iat, exp). No other personal data.
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
                [JwtRegisteredClaimNames.Email] = user.Email,
                ["name"] = user.FullName,
                ["role"] = user.Role,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString()
            }
        });

        return new TokenResponse(token, "Bearer", (int)Lifetime.TotalSeconds, UserDto.From(user));
    }
}
