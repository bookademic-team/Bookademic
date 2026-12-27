using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.OfficeHours;

/// <summary>
/// US-21 (#25, FR-M4-08): the checks of RedirectService before the transaction starts. Nothing may be cancelled or
/// created when one fails. The transaction itself (advisory lock, cancel + create, event) runs against PostgreSQL in
/// IntegrationTests/OfficeHours/RedirectEndpointTests.
/// </summary>
public class RedirectServiceTests
{
    private readonly OfficeHoursTestData _data = new();
    private readonly ImmediateUnitOfWork _unitOfWork = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly Guid _assistant = Guid.NewGuid();

    private RedirectService Service() =>
        new(_data.Db, _data.Booking, _unitOfWork, _events, new FakeTimeProvider(OfficeHoursTestData.Now));

    private static RedirectRequest To(Guid slotId) => new() { TargetSlotId = slotId };

    private Slot SupportSlot(DateTimeOffset? startsAt = null) =>
        _data.Slot(_data.Schedule(ScheduleType.SUPPORT, hostId: _assistant), startsAt ?? OfficeHoursTestData.Thursday1400.AddDays(7));

    /// <summary>An APPROVED appointment in the instructor's (HostId) office hours, and a free support slot of the assistant.</summary>
    private async Task<(Appointment Appointment, Slot Target)> ArrangeAsync(ReservationStatus status = ReservationStatus.APPROVED)
    {
        var appointment = _data.Appointment(_data.Slot(_data.Schedule(), OfficeHoursTestData.Thursday1400), Guid.NewGuid(), status);
        var target = SupportSlot();
        await _data.SaveAsync();
        return (appointment, target);
    }

    private async Task<DomainException> FailsAsync(Guid caller, Guid appointmentId, RedirectRequest request)
    {
        var ex = await Should.ThrowAsync<DomainException>(() => Service().RedirectAsync(caller, appointmentId, request));
        _unitOfWork.Calls.ShouldBe(0);
        _data.Booking.Cancelled.ShouldBeEmpty();
        _events.Published.ShouldBeEmpty();
        return ex;
    }

    [Fact]
    public async Task An_unknown_appointment_is_404()
    {
        var (_, target) = await ArrangeAsync();
        (await FailsAsync(_data.HostId, Guid.NewGuid(), To(target.Id))).Status.ShouldBe(404);
    }

    [Fact]
    public async Task Another_instructors_appointment_is_403()
    {
        var (appointment, target) = await ArrangeAsync();
        var ex = await FailsAsync(Guid.NewGuid(), appointment.Id, To(target.Id));
        ex.Status.ShouldBe(403);
        ex.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    [Theory]
    [InlineData(ScheduleType.SUPPORT)]
    [InlineData(ScheduleType.TRAINING)]
    public async Task Only_office_hour_appointments_can_be_redirected(ScheduleType type)
    {
        var appointment = _data.Appointment(_data.Slot(_data.Schedule(type), OfficeHoursTestData.Thursday1400), Guid.NewGuid(),
            ReservationStatus.APPROVED);
        var target = SupportSlot();
        await _data.SaveAsync();

        (await FailsAsync(_data.HostId, appointment.Id, To(target.Id))).Status.ShouldBe(403);
    }

    [Theory]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task An_appointment_that_is_not_APPROVED_is_409_INVALID_STATE_TRANSITION(ReservationStatus status)
    {
        var (appointment, target) = await ArrangeAsync(status);
        (await FailsAsync(_data.HostId, appointment.Id, To(target.Id))).Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task An_unknown_target_slot_is_404()
    {
        var (appointment, _) = await ArrangeAsync();
        (await FailsAsync(_data.HostId, appointment.Id, To(Guid.NewGuid()))).Status.ShouldBe(404);
    }

    [Theory]
    [InlineData(ScheduleType.OFFICE_HOUR)]
    [InlineData(ScheduleType.TRAINING)]
    public async Task A_target_that_is_not_a_support_slot_is_400_VALIDATION_ERROR(ScheduleType type)
    {
        var (appointment, _) = await ArrangeAsync();
        var target = _data.Slot(_data.Schedule(type, hostId: _assistant), OfficeHoursTestData.Thursday1400.AddDays(7));
        await _data.SaveAsync();

        (await FailsAsync(_data.HostId, appointment.Id, To(target.Id))).Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task A_booked_target_is_409_NO_AVAILABLE_SLOT()
    {
        var (appointment, target) = await ArrangeAsync();
        _data.Booking.Add(Guid.NewGuid(), target.Id, Guid.NewGuid(), ReservationStatus.APPROVED, target.StartsAt);

        (await FailsAsync(_data.HostId, appointment.Id, To(target.Id))).Code.ShouldBe(ErrorCodes.NoAvailableSlot);
    }

    [Fact]
    public async Task A_target_that_has_started_is_409_NO_AVAILABLE_SLOT()
    {
        var (appointment, _) = await ArrangeAsync();
        var started = SupportSlot(OfficeHoursTestData.Now.AddMinutes(-5));
        await _data.SaveAsync();

        (await FailsAsync(_data.HostId, appointment.Id, To(started.Id))).Code.ShouldBe(ErrorCodes.NoAvailableSlot);
    }

    [Fact]
    public async Task A_target_cancelled_by_a_day_cancellation_is_409_NO_AVAILABLE_SLOT()
    {
        var (appointment, _) = await ArrangeAsync();
        var cancelled = SupportSlot();
        _data.CancelSlot(cancelled);
        await _data.SaveAsync();

        (await FailsAsync(_data.HostId, appointment.Id, To(cancelled.Id))).Code.ShouldBe(ErrorCodes.NoAvailableSlot);
    }
}
