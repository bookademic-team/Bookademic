using Bookademic.SharedKernel.Errors;

namespace Bookademic.Booking.Core.Domain;

/// <summary>Rules that need no database, so they have plain unit tests (US-06, US-07).</summary>
public static class ReservationRules
{
    /// <summary>
    /// 400 INVALID_INTERVAL when the end is not after the start, or the start is in the past (SRS C1).
    /// Starting exactly now is allowed.
    /// </summary>
    public static void EnsureValidInterval(DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset now)
    {
        if (endsAt <= startsAt)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "endsAt must be later than startsAt.");
        if (startsAt < now)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "startsAt cannot be in the past.");
    }

    /// <summary>An empty or blank purpose means "no purpose"; otherwise surrounding spaces are removed.</summary>
    public static string? NormalizePurpose(string? purpose) =>
        string.IsNullOrWhiteSpace(purpose) ? null : purpose.Trim();

    /// <summary>US-08 / US-20: a rejection or cancellation reason of 5–500 characters (after trimming), else 400 VALIDATION_ERROR.</summary>
    public static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length is < 5 or > 500)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "reason must be 5–500 characters.");
        return trimmed;
    }

    /// <summary>An optional reason: blank means none, otherwise trimmed; longer than 500 → 400 VALIDATION_ERROR.</summary>
    public static string? NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return null;
        var trimmed = reason.Trim();
        if (trimmed.Length > 500)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "reason must be at most 500 characters.");
        return trimmed;
    }
}
