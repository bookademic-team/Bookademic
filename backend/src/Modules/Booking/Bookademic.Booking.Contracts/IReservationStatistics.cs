namespace Bookademic.Booking.Contracts;

/// <summary>
/// US-05 (#9, FR-M1-09): read-only view of the reservations for the usage report of M1. Implemented by M2.
/// A separate interface, so <see cref="IBookingEngine"/> and its test fakes stay unchanged.
/// </summary>
public interface IReservationStatistics
{
    /// <summary>Every reservation of <paramref name="kind"/> that starts in [<paramref name="from"/>, <paramref name="to"/>), any status.</summary>
    Task<IReadOnlyList<ReservationSnapshot>> ListStartingInAsync(ReservationKind kind, DateTimeOffset from, DateTimeOffset to,
        CancellationToken ct = default);
}
