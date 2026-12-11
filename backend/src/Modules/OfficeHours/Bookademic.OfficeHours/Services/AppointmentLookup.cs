using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>IAppointmentLookup for other modules (US-13, US-14, US-04): appointment + its slot and schedule.</summary>
public sealed class AppointmentLookup(OfficeHoursDbContext db) : IAppointmentLookup
{
    public async Task<AppointmentInfo?> FindAsync(Guid appointmentId, CancellationToken ct = default)
    {
        var row = await (
            from a in db.Appointments.AsNoTracking()
            join s in db.Slots.AsNoTracking() on a.SlotId equals s.Id
            join h in db.Schedules.AsNoTracking() on s.ScheduleId equals h.Id
            where a.Id == appointmentId
            select new { a.Id, s.ScheduleId, a.HostId, a.StudentId, h.Type, h.DeviceCategory, s.StartsAt, s.EndsAt }
        ).FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : new AppointmentInfo(row.Id, row.ScheduleId, row.HostId, row.StudentId, row.Type, row.DeviceCategory,
                row.StartsAt, row.EndsAt);
    }
}
