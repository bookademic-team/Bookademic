using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace Bookademic.Lab.Domain;

/// <summary>
/// lab.handover_codes: the one-time 6-digit check-out code of an approved lab reservation (US-15, FR-M3-09, FR-M3-10).
/// Only a salted hash is stored. A code is refused when it is wrong, used, expired or had 5 wrong attempts (NFR-SEC-06).
/// Table: Persistence/Sql/003.
/// </summary>
public sealed class HandoverCode
{
    public const int MaxFailedAttempts = 5;

    // The hasher does not use its user argument. PBKDF2 with a random salt and a constant-time comparison.
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object NoUser = new();

    private HandoverCode() { } // EF Core

    public HandoverCode(Guid reservationId) => ReservationId = reservationId;

    public Guid ReservationId { get; private set; }
    public string CodeHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public short FailedAttempts { get; private set; }

    /// <summary>Sets a new random code, which replaces the previous one, and returns it. It cannot be read again later.</summary>
    public string Renew(DateTimeOffset now, TimeSpan lifetime)
    {
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        CodeHash = Hasher.HashPassword(NoUser, code);
        ExpiresAt = now + lifetime;
        UsedAt = null;
        FailedAttempts = 0;
        return code;
    }

    /// <summary>
    /// True once, for the correct code before <see cref="ExpiresAt"/>; the code is then used. A wrong code counts as a
    /// failed attempt. The caller saves the change in both cases.
    /// </summary>
    public bool TryUse(string code, DateTimeOffset now)
    {
        if (UsedAt is not null || now >= ExpiresAt || FailedAttempts >= MaxFailedAttempts)
            return false;

        if (Hasher.VerifyHashedPassword(NoUser, CodeHash, code) == PasswordVerificationResult.Failed)
        {
            FailedAttempts++;
            return false;
        }

        UsedAt = now;
        return true;
    }
}
