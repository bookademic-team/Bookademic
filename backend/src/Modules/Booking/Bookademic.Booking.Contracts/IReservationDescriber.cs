namespace Bookademic.Booking.Contracts;

/// <summary>
/// US-10 (#14): gives the calendar a readable title for reservations whose details live in another module
/// (Strategy pattern, like <see cref="IEligibilityPolicy"/>). M3 describes LAB reservations (device name and room),
/// M4 describes APPOINTMENT reservations (schedule type, location). M2 stays independent of both:
/// a reservation without a describer, or one a describer does not know, gets a plain title.
/// Register with services.AddScoped&lt;IReservationDescriber, MyDescriber&gt;().
/// </summary>
public interface IReservationDescriber
{
    ReservationKind Kind { get; }

    /// <summary>Descriptions keyed by reservation id. Ids the module does not know are left out.</summary>
    Task<IReadOnlyDictionary<Guid, ReservationDescription>> DescribeAsync(
        IReadOnlyCollection<ReservationSnapshot> reservations, CancellationToken ct = default);
}

/// <param name="Title">e.g. "Oscilloscope training – B-204".</param>
/// <param name="ScheduleType">Appointments only: OFFICE_HOUR, SUPPORT or TRAINING (OpenAPI <c>ScheduleType</c>).
/// A string, because the enum belongs to M4 and contracts depend on nothing of ours.</param>
public sealed record ReservationDescription(string Title, string? ScheduleType = null);
