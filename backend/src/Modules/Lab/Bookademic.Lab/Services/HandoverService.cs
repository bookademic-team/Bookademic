using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Bookademic.Lab.Services;

/// <summary>Response of POST /reservations/{id}/handover-code (OpenAPI <c>HandoverCode</c>).</summary>
public sealed record HandoverCodeDto(string Code, DateTimeOffset ExpiresAt);

/// <summary>Body of POST /reservations/{id}/check-in (OpenAPI <c>CheckInRequest</c>). Not 6 digits → 400 VALIDATION_ERROR.</summary>
public sealed class CheckInRequest
{
    [Required, RegularExpression("^[0-9]{6}$", ErrorMessage = "code must be 6 digits.")]
    public string? Code { get; init; }
}

/// <summary>
/// US-15 (#19): hand a device over with a one-time code and take it back (FR-M3-09, FR-M3-10).
/// The code belongs to M3; every status change goes through M2 (IBookingEngine).
/// </summary>
public sealed class HandoverService(LabDbContext db, IBookingEngine booking, IUnitOfWork unitOfWork, TimeProvider clock,
    IConfiguration configuration)
{
    /// <summary>appsettings: "Handover": { "CodeLifetimeMinutes": 15 }, environment variable Handover__CodeLifetimeMinutes (SRS C5).</summary>
    public const string LifetimeKey = "Handover:CodeLifetimeMinutes";

    /// <summary>
    /// A new code for an APPROVED lab reservation, otherwise 409. It replaces a code issued before.
    /// 409 RESOURCE_IN_MAINTENANCE while the device is in maintenance: maintenance (US-16) keeps a reservation that has
    /// already started, but the device must not be handed over (#157).
    /// </summary>
    public Task<HandoverCodeDto> IssueCodeAsync(Guid reservationId, CancellationToken ct = default) =>
        unitOfWork.ExecuteAsync(async token =>
        {
            await LockAsync(reservationId, token);
            var reservation = await GetLabReservationAsync(reservationId, token);
            EnsureStatus(reservation, ReservationStatus.APPROVED);
            await EnsureNotInMaintenanceAsync(reservation.ResourceId, token);

            var handover = await db.HandoverCodes.FirstOrDefaultAsync(h => h.ReservationId == reservationId, token);
            if (handover is null)
            {
                handover = new HandoverCode(reservationId);
                db.HandoverCodes.Add(handover);
            }

            var lifetime = TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue(LifetimeKey, 15)));
            var code = handover.Renew(clock.GetUtcNow(), lifetime);
            await db.SaveChangesAsync(token);

            return new HandoverCodeDto(code, handover.ExpiresAt);
        }, ct);

    /// <summary>
    /// The correct code makes the reservation CHECKED_IN. Order: 404 → 400 for a code that was already used →
    /// 409 (not APPROVED) → 400 INVALID_HANDOVER_CODE (none issued, wrong, expired or too many attempts).
    /// </summary>
    public async Task<ReservationSnapshot> CheckInAsync(Guid reservationId, string code, Guid callerId, CancellationToken ct = default)
    {
        var checkedIn = await unitOfWork.ExecuteAsync(async token =>
        {
            await LockAsync(reservationId, token);
            var reservation = await GetLabReservationAsync(reservationId, token);

            var handover = await db.HandoverCodes.FirstOrDefaultAsync(h => h.ReservationId == reservationId, token);
            if (handover?.UsedAt is not null)
                return null;
            EnsureStatus(reservation, ReservationStatus.APPROVED);

            var accepted = handover?.TryUse(code, clock.GetUtcNow()) ?? false;
            await db.SaveChangesAsync(token);   // the used code, or the failed attempt

            return accepted ? await booking.CheckInAsync(reservationId, callerId, token) : null;
        }, ct);

        // Thrown after the commit: inside the transaction it would roll the failed attempt back.
        return checkedIn ?? throw DomainException.BadRequest(ErrorCodes.InvalidHandoverCode,
            "The handover code is wrong, used or expired.");
    }

    /// <summary>CHECKED_IN → COMPLETED. The engine also completes APPROVED (US-14 trainings), so the status is checked here.</summary>
    public async Task<ReservationSnapshot> ReturnAsync(Guid reservationId, Guid callerId, CancellationToken ct = default)
    {
        EnsureStatus(await GetLabReservationAsync(reservationId, ct), ReservationStatus.CHECKED_IN);
        return await booking.CompleteAsync(reservationId, callerId, Cause.USER, reason: null, ct);
    }

    private async Task<ReservationSnapshot> GetLabReservationAsync(Guid reservationId, CancellationToken ct)
    {
        var reservation = await booking.GetAsync(reservationId, ct) ?? throw DomainException.NotFound("Reservation not found.");
        if (reservation.Kind != ReservationKind.LAB)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition, "Only lab reservations have a handover.");
        return reservation;
    }

    private static void EnsureStatus(ReservationSnapshot reservation, ReservationStatus expected)
    {
        if (reservation.Status != expected)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                $"The reservation is {reservation.Status}, not {expected}.");
    }

    private async Task EnsureNotInMaintenanceAsync(Guid resourceId, CancellationToken ct)
    {
        if (await db.Resources.AnyAsync(r => r.Id == resourceId && r.Status == ResourceStatus.MAINTENANCE, ct))
            throw DomainException.Conflict(ErrorCodes.ResourceInMaintenance, "The resource is under maintenance.");
    }

    /// <summary>Requests for the same reservation run one after another, so parallel guesses cannot pass the attempt limit.</summary>
    private Task LockAsync(Guid reservationId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"lab.handover:{reservationId}"}, 0))", ct);
}
