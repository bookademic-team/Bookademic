using Bookademic.OfficeHours.Contracts;

namespace Bookademic.OfficeHours.Domain;

/// <summary>office_hours.office_hour_schedules (US-17): a weekly office, support or training hour of one host.</summary>
public sealed class OfficeHourSchedule
{
    private OfficeHourSchedule() { } // EF Core

    public OfficeHourSchedule(Guid id, Guid hostId, ScheduleType type, Weekday dayOfWeek, TimeOnly startTime,
        TimeOnly endTime, short slotMinutes, string location, string? deviceCategory)
    {
        Id = id;
        HostId = hostId;
        Type = type;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        EndTime = endTime;
        SlotMinutes = slotMinutes;
        Location = location;
        DeviceCategory = deviceCategory;
        Active = true;
    }

    public Guid Id { get; private set; }
    public Guid HostId { get; private set; }
    public ScheduleType Type { get; private set; }
    public Weekday DayOfWeek { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public short SlotMinutes { get; private set; }
    public string Location { get; private set; } = "";
    public string? DeviceCategory { get; private set; }
    public bool Active { get; private set; }

    /// <summary>Half-open [start, end) on the same weekday: 10:00–11:00 and 11:00–12:00 do not overlap.</summary>
    public bool OverlapsWith(Weekday day, TimeOnly start, TimeOnly end) =>
        DayOfWeek == day && StartTime < end && start < EndTime;
}
