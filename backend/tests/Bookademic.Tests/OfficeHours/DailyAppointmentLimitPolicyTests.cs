using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Tests.OfficeHours;

/// <summary>US-18 (#22), FR-M4-04: one approved appointment per student, host and Istanbul day.</summary>
public class DailyAppointmentLimitPolicyTests
{
    private readonly OfficeHoursTestData _data = new();
    private readonly Guid _student = Guid.NewGuid();

    private DailyAppointmentLimitPolicy Policy() =>
        new(_data.Db, new ServiceCollection().AddSingleton<IBookingEngine>(_data.Booking).BuildServiceProvider());

    private CreateReservation Command(Guid slotId) =>
        new(ReservationKind.APPOINTMENT, slotId, _student, OfficeHoursTestData.Thursday1400,
            OfficeHoursTestData.Thursday1400.AddMinutes(30), "topic", ReservationStatus.APPROVED);

    [Fact]
    public void The_policy_is_for_appointments() => Policy().Kind.ShouldBe(ReservationKind.APPOINTMENT);

    [Fact]
    public async Task The_first_appointment_of_the_day_is_allowed()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400);
        await _data.SaveAsync();

        (await Policy().CheckAsync(Command(slot.Id))).Allowed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_second_approved_appointment_with_the_same_host_that_day_is_409()
    {
        var schedule = _data.Schedule();
        var booked = _data.Slot(schedule, OfficeHoursTestData.Thursday1400);
        var wanted = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30));
        _data.Appointment(booked, _student, ReservationStatus.APPROVED);
        await _data.SaveAsync();

        var result = await Policy().CheckAsync(Command(wanted.Id));

        result.Allowed.ShouldBeFalse();
        result.Status.ShouldBe(409);
        result.ErrorCode.ShouldBe(ErrorCodes.DailyAppointmentLimit);
    }

    [Fact]
    public async Task A_cancelled_appointment_does_not_count()
    {
        var schedule = _data.Schedule();
        var cancelled = _data.Slot(schedule, OfficeHoursTestData.Thursday1400);
        var wanted = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30));
        _data.Appointment(cancelled, _student, ReservationStatus.CANCELLED);
        await _data.SaveAsync();

        (await Policy().CheckAsync(Command(wanted.Id))).Allowed.ShouldBeTrue();
    }

    [Fact]
    public async Task Another_day_or_another_host_does_not_count()
    {
        var schedule = _data.Schedule();
        var nextWeek = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddDays(7));
        var otherHost = _data.Slot(_data.Schedule(hostId: Guid.NewGuid()), OfficeHoursTestData.Thursday1400);
        var wanted = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30));
        _data.Appointment(nextWeek, _student, ReservationStatus.APPROVED);
        _data.Appointment(otherHost, _student, ReservationStatus.APPROVED);
        await _data.SaveAsync();

        (await Policy().CheckAsync(Command(wanted.Id))).Allowed.ShouldBeTrue();
    }

    [Fact]
    public async Task An_unknown_slot_is_left_to_the_caller() =>
        (await Policy().CheckAsync(Command(Guid.NewGuid()))).Allowed.ShouldBeTrue();
}
