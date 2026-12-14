namespace Bookademic.OfficeHours.Contracts;

/// <summary>Published by M4 after a day cancellation (US-20, Mirac). M1 notifies every affected student. ADR-0003.</summary>
public sealed record OfficeHourDayCancelled(
    Guid ScheduleId,
    Guid HostId,
    DateOnly Date,
    string Reason,
    IReadOnlyList<Guid> AppointmentIds,
    IReadOnlyList<Guid> StudentIds,
    DateTimeOffset OccurredAt);

/// <summary>Published by M4 after a redirection (US-21, Final release). ADR-0003.</summary>
public sealed record AppointmentRedirected(
    Guid OldAppointmentId,
    Guid NewAppointmentId,
    Guid StudentId,
    Guid NewHostId,
    DateTimeOffset OccurredAt);
