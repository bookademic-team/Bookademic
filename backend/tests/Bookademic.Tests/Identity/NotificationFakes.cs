using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;

namespace Bookademic.Tests.Identity;

/// <summary>IBookingEngine with only GetAsync, for the US-04 handlers (they only read reservations).</summary>
internal sealed class FakeBookingEngine : IBookingEngine
{
    public Dictionary<Guid, ReservationSnapshot> Reservations { get; } = [];

    public ReservationSnapshot Add(Guid ownerId, ReservationKind kind = ReservationKind.LAB, DateTimeOffset? start = null)
    {
        var from = start ?? new DateTimeOffset(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);
        var snapshot = new ReservationSnapshot(Guid.NewGuid(), kind, Guid.NewGuid(), ownerId, from, from.AddHours(1),
            null, ReservationStatus.APPROVED, from.AddDays(-1));
        Reservations[snapshot.Id] = snapshot;
        return snapshot;
    }

    public Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default) =>
        Task.FromResult(Reservations.GetValueOrDefault(reservationId));

    public Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<int> CancelUpcomingAsync(Guid resourceId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) => throw new NotSupportedException();

    // US-15
    public Task<ReservationSnapshot> CheckInAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) => throw new NotSupportedException();

    // ADR-0008
    public Task<ReservationSnapshot> MarkNoShowAsync(Guid reservationId, Guid changedBy, string? reason, CancellationToken ct = default) => throw new NotSupportedException();
}

/// <summary>IAppointmentLookup that knows one host per appointment.</summary>
internal sealed class FakeAppointmentLookup(Guid appointmentId, Guid hostId, Guid studentId) : IAppointmentLookup
{
    public Task<AppointmentInfo?> FindAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(id == appointmentId
            ? new AppointmentInfo(id, Guid.NewGuid(), hostId, studentId, ScheduleType.OFFICE_HOUR, null,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(20))
            : null);
}
