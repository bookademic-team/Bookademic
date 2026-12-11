using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bookademic.Identity.Services;

/// <summary>US-01: a student registers with a school e-mail (FR-M1-01, FR-M1-02).</summary>
public sealed class RegistrationService(
    IdentityDbContext db,
    EmailDomainPolicy domains,
    IPasswordHasher<User> hasher,
    TimeProvider clock)
{
    public const int MinFullNameLength = 2;

    public async Task<UserDto> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        // [StringLength] counts spaces, but the name is stored trimmed: "A " would pass the attribute and
        // then break ck_users_full_name in the database (500). Check the trimmed length here instead.
        if (request.FullName.Trim().Length < MinFullNameLength)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                $"fullName must have at least {MinFullNameLength} characters that are not spaces.");

        if (!domains.IsAllowed(request.Email))
            throw DomainException.BadRequest(ErrorCodes.EmailDomainNotAllowed, "Only school e-mail addresses can register.");

        var email = User.NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw EmailTaken();

        var user = User.RegisterStudent(email, request.FullName, clock.GetUtcNow());
        user.SetPasswordHash(hasher.HashPassword(user, request.Password));
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsDuplicateEmail(e))
        {
            // Two requests with the same e-mail at the same moment: the UNIQUE constraint decides.
            throw EmailTaken();
        }

        return UserDto.From(user);
    }

    /// <summary>SQLSTATE 23505 on the index uq_users_email. Without this the race would surface as 500.</summary>
    private static bool IsDuplicateEmail(DbUpdateException e) =>
        e.InnerException is PostgresException p
        && p.SqlState == PostgresErrorCodes.UniqueViolation
        && p.ConstraintName == "uq_users_email";

    private static DomainException EmailTaken() =>
        DomainException.Conflict(ErrorCodes.EmailAlreadyRegistered, "This e-mail address is already registered.");
}
