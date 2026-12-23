using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>US-05 (#9) Sıla: IOfficeHourUsage for the usage report of M1 (read-only).</summary>
public sealed class OfficeHourUsage(OfficeHoursDbContext db) : IOfficeHourUsage
{
    public async Task<IReadOnlyList<ScheduleUsage>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        // Npgsql writes timestamptz parameters in UTC only.
        var start = from.ToUniversalTime();
        var end = to.ToUniversalTime();
        var slots = await (
            from s in db.Slots.AsNoTracking()
            join h in db.Schedules.AsNoTracking() on s.ScheduleId equals h.Id
            where s.StartsAt >= start && s.StartsAt < end
            select new { SlotId = s.Id, s.ScheduleId, h.HostId, h.Type }
        ).ToListAsync(ct);
        if (slots.Count == 0) return [];

        var slotIds = slots.Select(s => s.SlotId).ToList();
        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => slotIds.Contains(a.SlotId))
            .Select(a => new { a.Id, a.SlotId })
            .ToListAsync(ct);
        var scheduleOfSlot = slots.ToDictionary(s => s.SlotId, s => s.ScheduleId);
        var appointmentsBySchedule = appointments.ToLookup(a => scheduleOfSlot[a.SlotId], a => a.Id);

        return slots
            .GroupBy(s => new { s.ScheduleId, s.HostId, s.Type })
            .Select(g => new ScheduleUsage(g.Key.ScheduleId, g.Key.HostId, g.Key.Type, g.Count(),
                appointmentsBySchedule[g.Key.ScheduleId].ToList()))
            .ToList();
    }
}
