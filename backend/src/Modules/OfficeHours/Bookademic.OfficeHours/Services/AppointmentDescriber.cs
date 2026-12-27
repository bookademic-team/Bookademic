using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>
/// US-10 (#14): calendar titles for appointments, with the schedule type, so the student can tell an office hour,
/// a support hour and a training apart. Examples: "Office hour – A-312", "Oscilloscope training – B-204".
/// </summary>
public sealed class AppointmentDescriber(OfficeHoursDbContext db) : IReservationDescriber
{
    public ReservationKind Kind => ReservationKind.APPOINTMENT;

    public async Task<IReadOnlyDictionary<Guid, ReservationDescription>> DescribeAsync(
        IReadOnlyCollection<ReservationSnapshot> reservations, CancellationToken ct = default)
    {
        var ids = reservations.Select(r => r.Id).ToList();
        var rows = await (
            from a in db.Appointments.AsNoTracking()
            join s in db.Slots.AsNoTracking() on a.SlotId equals s.Id
            join h in db.Schedules.AsNoTracking() on s.ScheduleId equals h.Id
            where ids.Contains(a.Id)
            select new { a.Id, h.Type, h.Location, h.DeviceCategory }
        ).ToListAsync(ct);

        return rows.ToDictionary(r => r.Id, r => new ReservationDescription(Title(r.Type, r.Location, r.DeviceCategory), r.Type.ToString()));
    }

    public static string Title(ScheduleType type, string location, string? deviceCategory) => type switch
    {
        ScheduleType.OFFICE_HOUR => $"Office hour – {location}",
        ScheduleType.SUPPORT => $"Support hour – {location}",
        ScheduleType.TRAINING when !string.IsNullOrWhiteSpace(deviceCategory) => $"{deviceCategory} training – {location}",
        _ => $"Training – {location}",
    };
}
