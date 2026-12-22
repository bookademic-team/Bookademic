using Bookademic.OfficeHours.Domain;
using Bookademic.SharedKernel.Time;

namespace Bookademic.OfficeHours.Services;

/// <summary>
/// US-17 "the system generates the slots": cuts every matching weekday of the next <see cref="WeeksAhead"/> weeks
/// into pieces of SlotMinutes, but never after the last day of the semester.
/// Times are Europe/Istanbul wall-clock times and are stored in UTC.
/// A remainder shorter than one slot is not used (14:00–15:50 with 30 minutes → 3 slots).
/// Slots that have already started are skipped.
/// </summary>
public static class SlotGenerator
{
    /// <summary>How far ahead slots are generated at most; the end of the semester usually comes first.</summary>
    public const int WeeksAhead = 16;

    /// <param name="lastDay">Last day (Europe/Istanbul) that may have slots, see <see cref="SemesterEnd"/>.</param>
    public static IReadOnlyList<Slot> Generate(OfficeHourSchedule schedule, DateTimeOffset now, DateOnly lastDay,
        int weeks = WeeksAhead)
    {
        var slots = new List<Slot>();
        var today = Istanbul.DateOf(now);
        var length = TimeSpan.FromMinutes(schedule.SlotMinutes);
        var target = schedule.DayOfWeek.ToDayOfWeek();

        for (var date = today; date < today.AddDays(7 * weeks) && date <= lastDay; date = date.AddDays(1))
        {
            if (date.DayOfWeek != target) continue;

            for (var start = schedule.StartTime.ToTimeSpan();
                 start + length <= schedule.EndTime.ToTimeSpan();
                 start += length)
            {
                var startsAt = ToUtc(date, start);
                if (startsAt <= now) continue;
                slots.Add(new Slot(Guid.NewGuid(), schedule.Id, schedule.HostId, schedule.Type,
                    startsAt, startsAt + length));
            }
        }
        return slots;
    }

    /// <summary>Number of slots one day of the schedule has (used to reject a range shorter than one slot).</summary>
    public static int SlotsPerDay(TimeOnly start, TimeOnly end, int slotMinutes) =>
        slotMinutes <= 0 ? 0 : (int)((end - start).TotalMinutes / slotMinutes);

    private static DateTimeOffset ToUtc(DateOnly date, TimeSpan localTime)
    {
        var local = date.ToDateTime(TimeOnly.FromTimeSpan(localTime), DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, Istanbul.Zone), TimeSpan.Zero);
    }
}
