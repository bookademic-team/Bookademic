namespace Bookademic.OfficeHours.Contracts;

/// <summary>US-05 (#9, FR-M1-09): slots and appointments per schedule for the usage report of M1. Implemented by M4.</summary>
public interface IOfficeHourUsage
{
    /// <summary>
    /// Every schedule with at least one slot that starts in [<paramref name="from"/>, <paramref name="to"/>), with the
    /// number of those slots (including slots of a cancelled day) and the ids of their appointments. An appointment id
    /// is also its reservation id in M2, where the status lives.
    /// </summary>
    Task<IReadOnlyList<ScheduleUsage>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}

public sealed record ScheduleUsage(Guid ScheduleId, Guid HostId, ScheduleType Type, int SlotCount,
    IReadOnlyList<Guid> AppointmentIds);
