using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Bookademic.Tests.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.OfficeHours;

/// <summary>US-17 (#21): checks before the transaction, GET /office-hours filters and GET /office-hours/{id}/slots.</summary>
public class OfficeHourServiceTests
{
    private readonly OfficeHoursTestData _data = new();
    private readonly ImmediateUnitOfWork _unitOfWork = new();

    private OfficeHourService Service() =>
        new(_data.Db, _data.Booking, _unitOfWork, new ConfigurationBuilder().Build(),
            new FakeTimeProvider(OfficeHoursTestData.Now));

    private static NewOfficeHourSchedule Request(ScheduleType type = ScheduleType.OFFICE_HOUR, string start = "14:00",
        string end = "16:00", int minutes = 30, string? deviceCategory = null) =>
        new()
        {
            Type = type,
            DayOfWeek = Weekday.THURSDAY,
            StartTime = start,
            EndTime = end,
            SlotMinutes = minutes,
            Location = "A-101",
            DeviceCategory = deviceCategory
        };

    // ---- POST /office-hours: checks before the transaction -----------------------------------------

    [Fact]
    public async Task A_research_assistant_cannot_define_an_office_hour()
    {
        (await Should.ThrowAsync<DomainException>(() =>
            Service().CreateAsync(_data.HostId, Roles.ResearchAssistant, Request()))).Status.ShouldBe(403);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task End_before_start_is_400_INVALID_INTERVAL()
    {
        (await Should.ThrowAsync<DomainException>(() =>
                Service().CreateAsync(_data.HostId, Roles.Instructor, Request(start: "16:00", end: "14:00"))))
            .Code.ShouldBe(ErrorCodes.InvalidInterval);
        _unitOfWork.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Training_without_a_device_category_is_400() =>
        (await Should.ThrowAsync<DomainException>(() =>
                Service().CreateAsync(_data.HostId, Roles.ResearchAssistant, Request(ScheduleType.TRAINING))))
            .Code.ShouldBe(ErrorCodes.ValidationError);

    // ---- GET /office-hours -------------------------------------------------------------------------

    [Fact]
    public async Task List_returns_active_schedules_ordered_by_day_and_start_time()
    {
        var thursdayLate = _data.Schedule(start: "15:00", end: "16:00");
        var monday = _data.Schedule(day: Weekday.MONDAY);
        var thursdayEarly = _data.Schedule(start: "09:00", end: "10:00");
        await _data.SaveAsync();

        var rows = await Service().ListAsync(null, null, null);

        rows.Select(r => r.Id).ShouldBe([monday.Id, thursdayEarly.Id, thursdayLate.Id]);
        rows[1].StartTime.ShouldBe("09:00");
        rows[1].EndTime.ShouldBe("10:00");
        rows[1].SlotMinutes.ShouldBe(30);
        rows[1].Active.ShouldBeTrue();
    }

    [Fact]
    public async Task List_filters_by_host_type_and_device_category()
    {
        var assistant = Guid.NewGuid();
        _data.Schedule();
        _data.Schedule(ScheduleType.SUPPORT, hostId: assistant);
        var training = _data.Schedule(ScheduleType.TRAINING, Weekday.FRIDAY, deviceCategory: "Oscilloscope", hostId: assistant);
        _data.Schedule(ScheduleType.TRAINING, Weekday.FRIDAY, "09:00", "10:00", "3D printer", assistant);
        await _data.SaveAsync();

        (await Service().ListAsync(_data.HostId, null, null)).ShouldHaveSingleItem().Type.ShouldBe(ScheduleType.OFFICE_HOUR);
        (await Service().ListAsync(assistant, null, null)).Count.ShouldBe(3);
        (await Service().ListAsync(null, ScheduleType.TRAINING, null)).Count.ShouldBe(2);
        (await Service().ListAsync(null, null, "  OSCILLOSCOPE ")).ShouldHaveSingleItem().Id.ShouldBe(training.Id);
    }

    // ---- GET /office-hours/{id}/slots --------------------------------------------------------------

    [Fact]
    public async Task Slots_in_the_window_are_listed_with_their_availability()
    {
        var schedule = _data.Schedule();
        var free = _data.Slot(schedule, OfficeHoursTestData.Thursday1400);
        var busy = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30));
        var cancelled = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(60));
        var started = _data.Slot(schedule, OfficeHoursTestData.Now.AddMinutes(-10));
        _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddDays(7)); // outside the window
        _data.CancelSlot(cancelled);
        await _data.SaveAsync();
        _data.Booking.BusyResources.Add(busy.Id);

        var slots = await Service().ListSlotsAsync(schedule.Id, OfficeHoursTestData.Now.AddHours(-1),
            OfficeHoursTestData.Now.AddDays(2), onlyAvailable: false);

        slots.Select(s => s.Id).ShouldBe([started.Id, free.Id, busy.Id, cancelled.Id]);
        slots.Select(s => s.Available).ShouldBe([false, true, false, false]);
        slots[1].HostId.ShouldBe(_data.HostId);
        slots[1].EndsAt.ShouldBe(OfficeHoursTestData.Thursday1400.AddMinutes(30));
    }

    [Fact]
    public async Task OnlyAvailable_keeps_the_bookable_slots()
    {
        var schedule = _data.Schedule();
        var free = _data.Slot(schedule, OfficeHoursTestData.Thursday1400);
        var busy = _data.Slot(schedule, OfficeHoursTestData.Thursday1400.AddMinutes(30));
        await _data.SaveAsync();
        _data.Booking.BusyResources.Add(busy.Id);

        var slots = await Service().ListSlotsAsync(schedule.Id, OfficeHoursTestData.Now,
            OfficeHoursTestData.Now.AddDays(2), onlyAvailable: true);

        slots.ShouldHaveSingleItem().Id.ShouldBe(free.Id);
    }

    [Fact]
    public async Task A_window_without_slots_is_an_empty_list()
    {
        var schedule = _data.Schedule();
        await _data.SaveAsync();

        (await Service().ListSlotsAsync(schedule.Id, OfficeHoursTestData.Now, OfficeHoursTestData.Now.AddDays(1), false))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_schedule_is_404_and_an_empty_window_is_400()
    {
        (await Should.ThrowAsync<DomainException>(() => Service().ListSlotsAsync(Guid.NewGuid(),
            OfficeHoursTestData.Now, OfficeHoursTestData.Now.AddDays(1), false))).Status.ShouldBe(404);
        (await Should.ThrowAsync<DomainException>(() => Service().ListSlotsAsync(Guid.NewGuid(),
            OfficeHoursTestData.Now, OfficeHoursTestData.Now, false))).Code.ShouldBe(ErrorCodes.InvalidInterval);
    }
}
