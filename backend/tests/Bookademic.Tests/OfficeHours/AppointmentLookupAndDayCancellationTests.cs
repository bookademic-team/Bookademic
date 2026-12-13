using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Bookademic.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.OfficeHours;

/// <summary>IAppointmentLookup (used by US-13, US-14, US-04): appointment joined with its slot and schedule.</summary>
public class AppointmentLookupTests
{
    private readonly OfficeHoursTestData _data = new();

    [Fact]
    public async Task Find_returns_host_student_type_category_and_times()
    {
        var student = Guid.NewGuid();
        var schedule = _data.Schedule(ScheduleType.TRAINING, deviceCategory: "Oscilloscope");
        var slot = _data.Slot(schedule, OfficeHoursTestData.Thursday1400);
        var appointment = _data.Appointment(slot, student, ReservationStatus.APPROVED);
        await _data.SaveAsync();

        var info = await new AppointmentLookup(_data.Db).FindAsync(appointment.Id);

        info.ShouldNotBeNull();
        info.ScheduleId.ShouldBe(schedule.Id);
        info.HostId.ShouldBe(_data.HostId);
        info.StudentId.ShouldBe(student);
        info.Type.ShouldBe(ScheduleType.TRAINING);
        info.DeviceCategory.ShouldBe("Oscilloscope");
        info.StartsAt.ShouldBe(OfficeHoursTestData.Thursday1400);
        info.EndsAt.ShouldBe(OfficeHoursTestData.Thursday1400.AddMinutes(30));
    }

    [Fact]
    public async Task Find_of_an_unknown_appointment_is_null() =>
        (await new AppointmentLookup(_data.Db).FindAsync(Guid.NewGuid())).ShouldBeNull();
}

/// <summary>
/// US-20 (#24): the checks CancelDayAsync makes before it opens the transaction (body, 404, 403).
/// The cancellation itself (advisory lock, bulk slot update) runs against PostgreSQL in
/// IntegrationTests/OfficeHours/DayCancellationEndpointTests.
/// </summary>
public class DayCancellationServiceTests
{
    private readonly OfficeHoursTestData _data = new();
    private readonly ImmediateUnitOfWork _unitOfWork = new();
    private readonly RecordingEventPublisher _events = new();

    private DayCancellationService Service() =>
        new(_data.Db, _data.Booking, _unitOfWork, _events, new FakeTimeProvider(OfficeHoursTestData.Now));

    private static DayCancellationRequest Request(DateOnly? date = null, string reason = "Instructor is ill") =>
        new() { Date = date ?? OfficeHoursTestData.Thursday, Reason = reason };

    [Fact]
    public async Task A_short_reason_is_400_before_anything_is_read()
    {
        (await Should.ThrowAsync<DomainException>(() =>
                Service().CancelDayAsync(Guid.NewGuid(), _data.HostId, Roles.Instructor, Request(reason: " ill "))))
            .Code.ShouldBe(ErrorCodes.ValidationError);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_date_is_400()
    {
        var request = new DayCancellationRequest { Date = null, Reason = "Instructor is ill" };

        (await Should.ThrowAsync<DomainException>(() =>
            Service().CancelDayAsync(Guid.NewGuid(), _data.HostId, Roles.Instructor, request))).Status.ShouldBe(400);
    }

    [Fact]
    public async Task A_date_in_the_past_is_400() =>
        (await Should.ThrowAsync<DomainException>(() => Service().CancelDayAsync(Guid.NewGuid(), _data.HostId,
            Roles.Instructor, Request(new DateOnly(2026, 12, 8))))).Code.ShouldBe(ErrorCodes.ValidationError);

    [Fact]
    public async Task An_unknown_schedule_is_404() =>
        (await Should.ThrowAsync<DomainException>(() =>
            Service().CancelDayAsync(Guid.NewGuid(), _data.HostId, Roles.Instructor, Request()))).Status.ShouldBe(404);

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Student)]
    [InlineData(Roles.ResearchAssistant)]
    public async Task Someone_who_is_not_the_host_secretary_or_admin_is_403(string role)
    {
        var schedule = _data.Schedule();
        await _data.SaveAsync();

        (await Should.ThrowAsync<DomainException>(() =>
            Service().CancelDayAsync(schedule.Id, Guid.NewGuid(), role, Request()))).Status.ShouldBe(403);
        _unitOfWork.Calls.ShouldBe(0);
        _events.Published.ShouldBeEmpty();
    }
}
