using Bookademic.OfficeHours.Contracts;

namespace Bookademic.OfficeHours.Domain;

/// <summary>office_hours.slots: one bookable piece of a schedule on a concrete date (times in UTC).</summary>
public sealed class Slot
{
    private Slot() { } // EF Core

    public Slot(Guid id, Guid scheduleId, Guid hostId, ScheduleType type, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        Id = id;
        ScheduleId = scheduleId;
        HostId = hostId;
        Type = type;
        StartsAt = startsAt.ToUniversalTime();
        EndsAt = endsAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid ScheduleId { get; private set; }
    public Guid HostId { get; private set; }
    public ScheduleType Type { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancelReason { get; private set; }
}
