using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.OfficeHours;

/// <summary>
/// US-18 (#22) and US-19 (#23): booking checks before the transaction, the student's own list, and the host's day list.
/// The transaction itself (advisory lock, EXCLUDE constraint) runs against PostgreSQL in the integration tests.
/// </summary>
public class AppointmentServiceTests
{
    private readonly OfficeHoursTestData _data = new();
    private readonly ImmediateUnitOfWork _unitOfWork = new();
    private readonly Guid _student = Guid.NewGuid();

    private AppointmentService Service()
    {
        var services = new ServiceCollection().AddSingleton<IBookingEngine>(_data.Booking).BuildServiceProvider();
        return new AppointmentService(_data.Db, _data.Booking, new DailyAppointmentLimitPolicy(_data.Db, services),
            _unitOfWork, new FakeTimeProvider(OfficeHoursTestData.Now));
    }

    private static NewAppointment Request(Guid slotId, string topic = "Questions about homework 3") =>
        new() { SlotId = slotId, Topic = topic };

    // ---- POST /appointments: checks before the transaction ------------------------------------------

    [Fact]
    public async Task A_short_topic_is_400_before_the_slot_is_read()
    {
        var ex = await Should.ThrowAsync<DomainException>(() => Service().BookAsync(_student, Request(Guid.NewGuid(), "help")));

        ex.Code.ShouldBe(ErrorCodes.ValidationError);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task An_unknown_slot_is_404() =>
        (await Should.ThrowAsync<DomainException>(() => Service().BookAsync(_student, Request(Guid.NewGuid()))))
            .Status.ShouldBe(404);

    [Fact]
    public async Task A_slot_that_has_started_is_400_INVALID_INTERVAL()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Now.AddMinutes(-5));
        await _data.SaveAsync();

        var ex = await Should.ThrowAsync<DomainException>(() => Service().BookAsync(_student, Request(slot.Id)));

        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_slot_with_an_active_reservation_is_409_SLOT_UNAVAILABLE()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400);
        _data.Appointment(slot, Guid.NewGuid(), ReservationStatus.APPROVED);
        await _data.SaveAsync();

        var ex = await Should.ThrowAsync<DomainException>(() => Service().BookAsync(_student, Request(slot.Id)));

        ex.Code.ShouldBe(ErrorCodes.SlotUnavailable);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_slot_cancelled_by_a_day_cancellation_is_409_SLOT_UNAVAILABLE()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400);
        _data.CancelSlot(slot);
        await _data.SaveAsync();

        (await Should.ThrowAsync<DomainException>(() => Service().BookAsync(_student, Request(slot.Id))))
            .Code.ShouldBe(ErrorCodes.SlotUnavailable);
    }

    // ---- US-22 (#26): help appointment about a lab reservation (checks before the transaction) ----------

    private static NewAppointment HelpRequest(Guid slotId, Guid reservationId) =>
        new() { SlotId = slotId, Topic = "The probe shows no signal", RelatedReservationId = reservationId };

    private Guid LabReservation(ReservationStatus status, Guid? owner = null, ReservationKind kind = ReservationKind.LAB) =>
        _data.Booking.Add(Guid.NewGuid(), Guid.NewGuid(), owner ?? _student, status,
            OfficeHoursTestData.Thursday1400.AddDays(1), kind).Id;

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.COMPLETED)]
    [InlineData(ReservationStatus.NO_SHOW)]
    public async Task Help_for_a_reservation_that_is_not_approved_or_checked_in_is_403(ReservationStatus status)
    {
        var slot = _data.Slot(_data.Schedule(ScheduleType.SUPPORT), OfficeHoursTestData.Thursday1400);
        await _data.SaveAsync();

        var ex = await Should.ThrowAsync<DomainException>(() =>
            Service().BookAsync(_student, HelpRequest(slot.Id, LabReservation(status))));

        ex.Status.ShouldBe(403);
        ex.Code.ShouldBe(ErrorCodes.Forbidden);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Help_for_someone_elses_an_unknown_or_an_appointment_reservation_is_403()
    {
        var slot = _data.Slot(_data.Schedule(ScheduleType.SUPPORT), OfficeHoursTestData.Thursday1400);
        await _data.SaveAsync();
        Guid[] notAllowed =
        [
            LabReservation(ReservationStatus.APPROVED, owner: Guid.NewGuid()),
            Guid.NewGuid(),
            LabReservation(ReservationStatus.APPROVED, kind: ReservationKind.APPOINTMENT)
        ];

        foreach (var reservationId in notAllowed)
            (await Should.ThrowAsync<DomainException>(() =>
                    Service().BookAsync(_student, HelpRequest(slot.Id, reservationId))))
                .Status.ShouldBe(403);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(ScheduleType.OFFICE_HOUR)]
    [InlineData(ScheduleType.TRAINING)]
    public async Task Help_outside_a_support_hour_is_400(ScheduleType type)
    {
        var slot = _data.Slot(_data.Schedule(type), OfficeHoursTestData.Thursday1400);
        await _data.SaveAsync();

        var ex = await Should.ThrowAsync<DomainException>(() =>
            Service().BookAsync(_student, HelpRequest(slot.Id, LabReservation(ReservationStatus.APPROVED))));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    // ---- GET /appointments/my ----------------------------------------------------------------------

    [Fact]
    public async Task ListMine_returns_only_the_students_appointments_by_start_time_with_status_from_M2()
    {
        var schedule = _data.Schedule();
        var later = _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddDays(7)), _student,
            ReservationStatus.CANCELLED);
        var first = _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400), _student,
            ReservationStatus.APPROVED);
        _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30)), Guid.NewGuid(),
            ReservationStatus.APPROVED);
        await _data.SaveAsync();

        var rows = await Service().ListMineAsync(_student, null, null, null);

        rows.Select(r => r.Id).ShouldBe([first.Id, later.Id]);
        rows[0].Status.ShouldBe(ReservationStatus.APPROVED);
        rows[0].Location.ShouldBe("A-101");
        rows[0].Topic.ShouldBe("Questions about homework 3");
        rows[0].ScheduleType.ShouldBe(ScheduleType.OFFICE_HOUR);
        rows[1].Status.ShouldBe(ReservationStatus.CANCELLED);
    }

    [Fact]
    public async Task ListMine_filters_by_window_and_status()
    {
        var schedule = _data.Schedule();
        var thisWeek = _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400), _student,
            ReservationStatus.APPROVED);
        _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddDays(7)), _student,
            ReservationStatus.APPROVED);
        _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30)), _student,
            ReservationStatus.CANCELLED);
        await _data.SaveAsync();

        var rows = await Service().ListMineAsync(_student, OfficeHoursTestData.Now,
            OfficeHoursTestData.Now.AddDays(3), ReservationStatus.APPROVED);

        rows.ShouldHaveSingleItem().Id.ShouldBe(thisWeek.Id);
    }

    [Fact]
    public async Task ListMine_skips_an_appointment_that_M2_does_not_know()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400);
        var appointment = _data.Appointment(slot, _student, ReservationStatus.APPROVED);
        await _data.SaveAsync();
        _data.Booking.Reservations.Remove(appointment.Id);

        (await Service().ListMineAsync(_student, null, null, null)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ListMine_with_to_not_after_from_is_400() =>
        (await Should.ThrowAsync<DomainException>(() =>
                Service().ListMineAsync(_student, OfficeHoursTestData.Now, OfficeHoursTestData.Now, null)))
            .Code.ShouldBe(ErrorCodes.InvalidInterval);

    // ---- GET /appointments/incoming ----------------------------------------------------------------

    [Fact]
    public async Task ListIncoming_returns_the_hosts_appointments_of_that_Istanbul_day_in_order()
    {
        var schedule = _data.Schedule();
        var second = _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30)),
            Guid.NewGuid(), ReservationStatus.CANCELLED);
        var first = _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400), _student,
            ReservationStatus.APPROVED);
        _data.Appointment(_data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddDays(7)), _student,
            ReservationStatus.APPROVED);
        var otherHost = _data.Schedule(hostId: Guid.NewGuid());
        _data.Appointment(_data.Slot(otherHost, OfficeHoursTestData.Thursday1400), _student, ReservationStatus.APPROVED);
        await _data.SaveAsync();

        var rows = await Service().ListIncomingAsync(_data.HostId, OfficeHoursTestData.Thursday);

        rows.Select(r => r.Id).ShouldBe([first.Id, second.Id]);
        rows[0].Status.ShouldBe(ReservationStatus.APPROVED);
        rows[1].Status.ShouldBe(ReservationStatus.CANCELLED);
    }

    [Fact]
    public async Task ListIncoming_reports_a_slot_cancelled_by_a_day_cancellation_as_CANCELLED()
    {
        var slot = _data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400);
        _data.Appointment(slot, _student, ReservationStatus.APPROVED);
        _data.CancelSlot(slot);
        await _data.SaveAsync();

        var rows = await Service().ListIncomingAsync(_data.HostId, OfficeHoursTestData.Thursday);

        rows.ShouldHaveSingleItem().Status.ShouldBe(ReservationStatus.CANCELLED);
    }

    [Fact]
    public async Task ListIncoming_skips_an_appointment_that_M2_does_not_know()
    {
        var appointment = _data.Appointment(_data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400), _student,
            ReservationStatus.APPROVED);
        await _data.SaveAsync();
        _data.Booking.Reservations.Remove(appointment.Id);

        (await Service().ListIncomingAsync(_data.HostId, OfficeHoursTestData.Thursday)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ListIncoming_without_a_date_is_400() =>
        (await Should.ThrowAsync<DomainException>(() => Service().ListIncomingAsync(_data.HostId, null)))
            .Code.ShouldBe(ErrorCodes.ValidationError);
}
