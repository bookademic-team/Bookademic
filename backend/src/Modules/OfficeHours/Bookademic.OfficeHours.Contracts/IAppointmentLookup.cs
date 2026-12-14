namespace Bookademic.OfficeHours.Contracts;

public enum ScheduleType { OFFICE_HOUR, SUPPORT, TRAINING }

/// <summary>
/// Read-only view of an appointment for other modules: M3 (US-13 "appointment of the caller",
/// US-14 "is it a TRAINING appointment") and M1 (US-04 notification recipient = host).
/// Implemented by M4 (Emir, with US-18). Status is not here: ask IBookingEngine.GetAsync(id), the id is the same.
/// </summary>
public interface IAppointmentLookup
{
    Task<AppointmentInfo?> FindAsync(Guid appointmentId, CancellationToken ct = default);
}

public sealed record AppointmentInfo(
    Guid Id,
    Guid ScheduleId,
    Guid HostId,
    Guid StudentId,
    ScheduleType Type,
    string? DeviceCategory,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt);
