using Bookademic.Booking.Contracts;

namespace Bookademic.Tests.Fakes;

/// <summary>
/// IBookingEngine kept in a dictionary, for the M3/M4 services that use M2 only through its contract.
/// Status changes follow the same rules as the real engine (FR-M2-08 is tested on Reservation itself).
/// </summary>
internal sealed class InMemoryBookingEngine : IBookingEngine
{
    private static readonly ReservationStatus[] Active =
        [ReservationStatus.PENDING, ReservationStatus.APPROVED, ReservationStatus.CHECKED_IN];

    public Dictionary<Guid, ReservationSnapshot> Reservations { get; } = [];
    public HashSet<Guid> BusyResources { get; } = [];
    public List<(Guid Id, Cause Cause, string? Reason)> Cancelled { get; } = [];
    public List<Guid> Completed { get; } = [];

    public ReservationSnapshot Add(Guid id, Guid resourceId, Guid ownerId, ReservationStatus status,
        DateTimeOffset startsAt, ReservationKind kind = ReservationKind.APPOINTMENT, int minutes = 30)
    {
        var snapshot = new ReservationSnapshot(id, kind, resourceId, ownerId, startsAt, startsAt.AddMinutes(minutes),
            null, status, startsAt.AddDays(-1));
        Reservations[id] = snapshot;
        return snapshot;
    }

    public Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default) =>
        Task.FromResult(Reservations.GetValueOrDefault(reservationId));

    public Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default)
    {
        var snapshot = new ReservationSnapshot(Guid.NewGuid(), command.Kind, command.ResourceId, command.OwnerId,
            command.StartsAt, command.EndsAt, command.Purpose, command.InitialStatus, DateTimeOffset.UtcNow);
        Reservations[snapshot.Id] = snapshot;
        return Task.FromResult(snapshot);
    }

    public Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        Task.FromResult(Move(reservationId, ReservationStatus.APPROVED));

    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) =>
        Task.FromResult(Move(reservationId, ReservationStatus.REJECTED));

    public Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        Cancelled.Add((reservationId, cause, reason));
        return Task.FromResult(Move(reservationId, ReservationStatus.CANCELLED));
    }

    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        Completed.Add(reservationId);
        return Task.FromResult(Move(reservationId, ReservationStatus.COMPLETED));
    }

    public Task<int> CancelUpcomingAsync(Guid resourceId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        var upcoming = Reservations.Values
            .Where(r => r.ResourceId == resourceId
                        && r.Status is ReservationStatus.PENDING or ReservationStatus.APPROVED
                        && r.StartsAt > DateTimeOffset.UtcNow)
            .Select(r => r.Id)
            .ToList();
        foreach (var id in upcoming)
        {
            Cancelled.Add((id, cause, reason));
            Move(id, ReservationStatus.CANCELLED);
        }
        return Task.FromResult(upcoming.Count);
    }

    public Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default) =>
        Task.FromResult(Reservations.Values.Any(r => r.ResourceId == resourceId && Active.Contains(r.Status)));

    public Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default) =>
        Task.FromResult(Reservations.Values.Count(r =>
            r.OwnerId == ownerId && r.Status == ReservationStatus.APPROVED && resourceIds.Contains(r.ResourceId)));

    public Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds, DateTimeOffset from,
        DateTimeOffset to, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(resourceIds.Where(BusyResources.Contains).ToHashSet());

    // US-15
    public Task<ReservationSnapshot> CheckInAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        Task.FromResult(Move(reservationId, ReservationStatus.CHECKED_IN));

    // ADR-0008
    public List<Guid> NoShows { get; } = [];

    public Task<ReservationSnapshot> MarkNoShowAsync(Guid reservationId, Guid changedBy, string? reason,
        CancellationToken ct = default)
    {
        NoShows.Add(reservationId);
        return Task.FromResult(Move(reservationId, ReservationStatus.NO_SHOW));
    }

    private ReservationSnapshot Move(Guid id, ReservationStatus to)
    {
        var updated = Reservations[id] with { Status = to };
        Reservations[id] = updated;
        return updated;
    }
}
