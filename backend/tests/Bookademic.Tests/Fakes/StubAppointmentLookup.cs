using Bookademic.OfficeHours.Contracts;

namespace Bookademic.Tests.Fakes;

/// <summary>IAppointmentLookup backed by a dictionary (M3 reads appointments only through this M4 contract).</summary>
internal sealed class StubAppointmentLookup : IAppointmentLookup
{
    public Dictionary<Guid, AppointmentInfo> Appointments { get; } = [];

    public AppointmentInfo Add(Guid hostId, Guid studentId, ScheduleType type, string? deviceCategory, DateTimeOffset startsAt)
    {
        var info = new AppointmentInfo(Guid.NewGuid(), Guid.NewGuid(), hostId, studentId, type, deviceCategory,
            startsAt, startsAt.AddMinutes(30));
        Appointments[info.Id] = info;
        return info;
    }

    public Task<AppointmentInfo?> FindAsync(Guid appointmentId, CancellationToken ct = default) =>
        Task.FromResult(Appointments.GetValueOrDefault(appointmentId));
}
