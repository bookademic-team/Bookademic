namespace Bookademic.Booking.Contracts;

/// <summary>
/// Resource-specific rules plugged into M2 (Strategy pattern, ADR-0001 rule 2).
/// M3 implements it for LAB (maintenance, lab approval, training — US-06),
/// M4 for APPOINTMENT (one approved appointment per staff member per day — US-18).
/// Register with services.AddScoped&lt;IEligibilityPolicy, MyPolicy&gt;(). M2 calls every policy whose Kind matches.
/// </summary>
public interface IEligibilityPolicy
{
    ReservationKind Kind { get; }

    Task<EligibilityResult> CheckAsync(CreateReservation request, CancellationToken ct = default);
}

public sealed record EligibilityResult(bool Allowed, int Status = 200, string? ErrorCode = null, string? Detail = null)
{
    public static readonly EligibilityResult Ok = new(true);

    public static EligibilityResult Deny(int status, string errorCode, string? detail = null) =>
        new(false, status, errorCode, detail);
}
