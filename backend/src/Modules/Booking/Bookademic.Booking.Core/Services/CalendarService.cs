using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Services;

/// <summary>
/// US-10 (#14, FR-M2-11): GET /me/calendar – the caller's own appointments, trainings and lab reservations
/// that overlap [from, to), in time order. Titles come from the <see cref="IReservationDescriber"/>s of M3 and M4.
/// </summary>
public sealed class CalendarService(BookingDbContext db, IEnumerable<IReservationDescriber> describers)
{
    public async Task<IReadOnlyList<CalendarEntryDto>> GetAsync(Guid callerId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        if (to <= from)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "to must be later than from.");

        var fromUtc = from.UtcDateTime;
        var toUtc = to.UtcDateTime;
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.OwnerId == callerId)   // only the caller's own bookings (NFR-PRIV-02)
            .Where(r => r.Period.UpperBound > fromUtc && r.Period.LowerBound < toUtc)
            .OrderBy(r => r.Period.LowerBound).ThenBy(r => r.Id)
            .ToListAsync(ct);

        var snapshots = rows.Select(r => r.ToSnapshot()).ToList();
        var descriptions = new Dictionary<Guid, ReservationDescription>();
        foreach (var group in snapshots.GroupBy(s => s.Kind))
            foreach (var describer in describers.Where(d => d.Kind == group.Key))
                foreach (var (id, description) in await describer.DescribeAsync(group.ToList(), ct))
                    descriptions[id] = description;

        return snapshots.Select(s => CalendarEntryDto.From(s, descriptions.GetValueOrDefault(s.Id))).ToList();
    }
}

/// <summary>One item of GET /me/calendar (OpenAPI <c>CalendarEntry</c>).</summary>
public sealed record CalendarEntryDto(
    Guid ReservationId,
    ReservationKind Kind,
    string? ScheduleType,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    ReservationStatus Status)
{
    public static string DefaultTitle(ReservationKind kind) => kind == ReservationKind.LAB ? "Lab reservation" : "Appointment";

    public static CalendarEntryDto From(ReservationSnapshot r, ReservationDescription? description) =>
        new(r.Id, r.Kind, description?.ScheduleType, description?.Title ?? DefaultTitle(r.Kind), r.StartsAt, r.EndsAt, r.Status);
}

/// <summary>Query string of GET /me/calendar: both are required (OpenAPI FromDateTime / ToDateTime), else 400 VALIDATION_ERROR.</summary>
public sealed class CalendarRange
{
    [System.ComponentModel.DataAnnotations.Required]
    public DateTimeOffset? From { get; init; }

    [System.ComponentModel.DataAnnotations.Required]
    public DateTimeOffset? To { get; init; }
}
