using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.Tests.Fakes;

namespace Bookademic.Tests.OfficeHours;

/// <summary>An in-memory office_hours schema with one host, for the M4 service tests.</summary>
internal sealed class OfficeHoursTestData
{
    // Wednesday 9 Dec 2026, 10:00 Istanbul (07:00 UTC).
    public static readonly DateTimeOffset Now = new(2026, 12, 9, 7, 0, 0, TimeSpan.Zero);
    // Thursday 10 Dec 2026, 14:00 Istanbul (11:00 UTC).
    public static readonly DateTimeOffset Thursday1400 = new(2026, 12, 10, 11, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Thursday = new(2026, 12, 10);

    public OfficeHoursDbContext Db { get; } = TestDb.Create<OfficeHoursDbContext>(o => new OfficeHoursDbContext(o));
    public InMemoryBookingEngine Booking { get; } = new();
    public Guid HostId { get; } = Guid.NewGuid();

    public OfficeHourSchedule Schedule(ScheduleType type = ScheduleType.OFFICE_HOUR, Weekday day = Weekday.THURSDAY,
        string start = "14:00", string end = "16:00", string? deviceCategory = null, Guid? hostId = null)
    {
        var schedule = new OfficeHourSchedule(Guid.NewGuid(), hostId ?? HostId, type, day, TimeOnly.Parse(start),
            TimeOnly.Parse(end), 30, "A-101", deviceCategory);
        Db.Schedules.Add(schedule);
        return schedule;
    }

    public Slot Slot(OfficeHourSchedule schedule, DateTimeOffset startsAt)
    {
        var slot = new Slot(Guid.NewGuid(), schedule.Id, schedule.HostId, schedule.Type, startsAt, startsAt.AddMinutes(30));
        Db.Slots.Add(slot);
        return slot;
    }

    /// <summary>A booked slot: office_hours.appointments row plus its M2 reservation (same id).</summary>
    public Appointment Appointment(Slot slot, Guid studentId, Bookademic.Booking.Contracts.ReservationStatus status,
        string topic = "Questions about homework 3")
    {
        var appointment = new Appointment(Guid.NewGuid(), slot.Id, slot.HostId, studentId, topic);
        Db.Appointments.Add(appointment);
        Booking.Add(appointment.Id, slot.Id, studentId, status, slot.StartsAt);
        return appointment;
    }

    /// <summary>Marks a slot as cancelled by a day cancellation (US-20); the setter is private, as in production.</summary>
    public void CancelSlot(Slot slot, string reason = "Instructor is ill")
    {
        Db.Entry(slot).Property(s => s.CancelledAt).CurrentValue = Now;
        Db.Entry(slot).Property(s => s.CancelReason).CurrentValue = reason;
    }

    public async Task SaveAsync()
    {
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }
}
