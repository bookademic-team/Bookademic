using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Identity.Services;

/// <summary>US-02: log in with e-mail and password (FR-M1-03) and read the current user (FR-M1-04).</summary>
public sealed class LoginService(IdentityDbContext db, IPasswordHasher<User> hasher, JwtTokenIssuer tokens)
{
    // Hash of a random password. Checked when the e-mail is unknown, so that an unknown e-mail
    // takes as long as a wrong password and the timing does not reveal which accounts exist.
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = User.NormalizeEmail(request.Email);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
        {
            hasher.VerifyHashedPassword(null!, DummyHash, request.Password);
            throw InvalidCredentials();
        }

        if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            throw InvalidCredentials();

        return tokens.Issue(user);
    }

    /// <summary>GET /users/me. A valid token for a user that no longer exists is treated as an invalid token (401).</summary>
    public async Task<UserDto> GetCurrentAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        return user is null
            ? throw new DomainException(401, ErrorCodes.Unauthorized, "The user of this token no longer exists.")
            : UserDto.From(user);
    }

    // ADR-0002 §2: the same 401 for an unknown e-mail and a wrong password.
    private static DomainException InvalidCredentials() =>
        new(401, ErrorCodes.Unauthorized, "E-mail or password is incorrect.");
}
