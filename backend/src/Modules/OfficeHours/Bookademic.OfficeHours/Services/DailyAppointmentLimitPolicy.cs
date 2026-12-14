using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.OfficeHours.Services;

/// <summary>
/// US-18 (#22), FR-M4-04: a student may hold only ONE approved appointment with the same staff member
/// (instructor or research assistant) on the same day. The day is the Europe/Istanbul date of the slot.
/// Only APPROVED appointments count; a CANCELLED one does not (SRS C5).
/// Registered as the IEligibilityPolicy for APPOINTMENT, so M2 also runs it in CreateAsync (US-06),
/// and called directly by AppointmentService before the reservation is created (sequence diagram US-18).
/// </summary>
public sealed class DailyAppointmentLimitPolicy(OfficeHoursDbContext db, IServiceProvider services) : IEligibilityPolicy
{
    public ReservationKind Kind => ReservationKind.APPOINTMENT;

    public async Task<EligibilityResult> CheckAsync(CreateReservation request, CancellationToken ct = default)
    {
        var slot = await db.Slots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.ResourceId, ct);
        if (slot is null)
            return EligibilityResult.Ok; // the caller reports 404 for an unknown slot

        var (dayStart, dayEnd) = IstanbulDay(slot.StartsAt);
        var sameDaySlots = await db.Slots.AsNoTracking()
            .Where(s => s.HostId == slot.HostId && s.StartsAt >= dayStart && s.StartsAt < dayEnd)
            .Select(s => s.Id)
            .ToListAsync(ct);

        // Resolved here, not in the constructor: BookingEngine itself receives every IEligibilityPolicy.
        var booking = services.GetRequiredService<IBookingEngine>();
        var approved = await booking.CountApprovedAsync(request.OwnerId, sameDaySlots, ct);

        return approved == 0
            ? EligibilityResult.Ok
            : EligibilityResult.Deny(409, ErrorCodes.DailyAppointmentLimit,
                "You can book only one appointment per day with the same staff member.");
    }

    /// <summary>[00:00, next 00:00) of the Istanbul date of <paramref name="instant"/>, in UTC.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) IstanbulDay(DateTimeOffset instant) =>
        IstanbulDay(Istanbul.DateOf(instant));

    /// <summary>[00:00, next 00:00) of the Istanbul <paramref name="date"/>, in UTC. (US-19 GET /appointments/incoming)</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) IstanbulDay(DateOnly date)
    {
        static DateTimeOffset Midnight(DateOnly d) => new(
            TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Istanbul.Zone),
            TimeSpan.Zero);
        return (Midnight(date), Midnight(date.AddDays(1)));
    }
}
