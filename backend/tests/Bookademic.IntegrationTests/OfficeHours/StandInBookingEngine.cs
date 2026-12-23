using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.IntegrationTests.OfficeHours;

/// <summary>
/// TEMPORARY test stand-in until US-06 (#10, Mürsel) implements BookingEngine.CreateAsync.
/// CreateAsync writes the reservation + first history row exactly as database.md §2.2 describes, so the
/// EXCLUDE constraint (409 SLOT_UNAVAILABLE) and the shared transaction are real. Every other method is the
/// real BookingEngine. When US-06 is merged, delete this file and the WithWebHostBuilder in AppointmentsEndpointTests.
/// </summary>
internal sealed class StandInBookingEngine(BookingEngine real, BookingDbContext db) : IBookingEngine
{
    public async Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default)
    {
        if (command.EndsAt <= command.StartsAt)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval);

        var reservation = new Reservation(Guid.NewGuid(), command.Kind, command.ResourceId, command.OwnerId,
            command.StartsAt, command.EndsAt, command.Purpose, command.InitialStatus);
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, command.InitialStatus, command.OwnerId, null));
        await db.SaveChangesAsync(ct);   // 23P01 → 409 SLOT_UNAVAILABLE (ProblemDetailsSetup)
        return reservation.ToSnapshot();
    }

    public Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        real.ApproveAsync(reservationId, changedBy, ct);

    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) =>
        real.RejectAsync(reservationId, changedBy, reason, ct);

    public Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        real.CancelAsync(reservationId, changedBy, cause, reason, ct);

    public Task<ReservationSnapshot> CheckInAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        real.CheckInAsync(reservationId, changedBy, ct);

    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        real.CompleteAsync(reservationId, changedBy, cause, reason, ct);

    public Task<int> CancelUpcomingAsync(Guid resourceId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        real.CancelUpcomingAsync(resourceId, changedBy, cause, reason, ct);

    public Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default) =>
        real.GetAsync(reservationId, ct);

    // ADR-0008
    public Task<ReservationSnapshot> MarkNoShowAsync(Guid reservationId, Guid changedBy, string? reason, CancellationToken ct = default) =>
        real.MarkNoShowAsync(reservationId, changedBy, reason, ct);

    public Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default) =>
        real.HasActiveReservationAsync(resourceId, ct);

    public Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default) =>
        real.CountApprovedAsync(ownerId, resourceIds, ct);

    public Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds, DateTimeOffset from,
        DateTimeOffset to, CancellationToken ct = default) =>
        real.FindBusyResourcesAsync(resourceIds, from, to, ct);
}
