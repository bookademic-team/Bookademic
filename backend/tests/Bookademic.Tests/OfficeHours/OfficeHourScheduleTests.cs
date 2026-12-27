using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;

namespace Bookademic.Tests.OfficeHours;

// US-17 (#21) – weekly office, support and training hours.
public class SlotGeneratorTests
{
    private static readonly Guid Host = Guid.NewGuid();

    // Wednesday 9 Dec 2026, 10:00 Istanbul (07:00 UTC)
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 7, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly NoLimit = DateOnly.MaxValue;

    private static OfficeHourSchedule Schedule(Weekday day, string start, string end, short minutes) =>
        new(Guid.NewGuid(), Host, ScheduleType.OFFICE_HOUR, day, TimeOnly.Parse(start), TimeOnly.Parse(end),
            minutes, "A-101", null);

    [Fact]
    public void Cuts_the_range_into_slots_of_the_given_length_every_week()
    {
        var slots = SlotGenerator.Generate(Schedule(Weekday.THURSDAY, "14:00", "16:00", 30), Now, NoLimit, weeks: 2);

        slots.Count.ShouldBe(8); // 4 per day × 2 Thursdays
        slots[0].StartsAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero)); // 14:00 Istanbul = 11:00 UTC
        slots[0].EndsAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 11, 30, 0, TimeSpan.Zero));
        slots[4].StartsAt.ShouldBe(new DateTimeOffset(2026, 12, 17, 11, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Slots_are_back_to_back_and_copy_host_type_and_schedule()
    {
        var schedule = Schedule(Weekday.FRIDAY, "09:00", "10:00", 20);
        var slots = SlotGenerator.Generate(schedule, Now, NoLimit, weeks: 1);

        slots.Count.ShouldBe(3);
        slots[1].StartsAt.ShouldBe(slots[0].EndsAt);
        slots.ShouldAllBe(s => s.ScheduleId == schedule.Id && s.HostId == Host && s.Type == ScheduleType.OFFICE_HOUR);
        slots.Select(s => s.Id).Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public void A_remainder_shorter_than_one_slot_is_not_used()
    {
        var slots = SlotGenerator.Generate(Schedule(Weekday.FRIDAY, "14:00", "15:50", 30), Now, NoLimit, weeks: 1);
        slots.Count.ShouldBe(3);
        slots[^1].EndsAt.ShouldBe(new DateTimeOffset(2026, 12, 11, 12, 30, 0, TimeSpan.Zero)); // 15:30 Istanbul
    }

    [Fact]
    public void Slots_that_already_started_today_are_skipped()
    {
        // today is Wednesday 10:00 Istanbul: 09:00 and 09:30 have passed, 10:00 has started too
        var slots = SlotGenerator.Generate(Schedule(Weekday.WEDNESDAY, "09:00", "11:00", 30), Now, NoLimit, weeks: 1);
        slots.Count.ShouldBe(1);
        slots[0].StartsAt.ShouldBe(new DateTimeOffset(2026, 12, 9, 7, 30, 0, TimeSpan.Zero)); // 10:30 Istanbul
    }

    [Fact]
    public void Default_horizon_is_sixteen_weeks()
    {
        var slots = SlotGenerator.Generate(Schedule(Weekday.MONDAY, "10:00", "11:00", 60), Now, NoLimit);
        slots.Count.ShouldBe(SlotGenerator.WeeksAhead);
    }

    [Theory]
    [InlineData("2027-01-31", "2027-01-25")]  // the semester ends on a Sunday: the Monday before is the last one
    [InlineData("2027-01-25", "2027-01-25")]  // the last day itself still has slots
    [InlineData("2027-01-24", "2027-01-18")]
    public void No_slot_is_generated_after_the_last_day_of_the_semester(string lastDay, string lastSlotDay)
    {
        var slots = SlotGenerator.Generate(Schedule(Weekday.MONDAY, "10:00", "11:00", 60), Now, DateOnly.Parse(lastDay));
        DateOnly.FromDateTime(slots[^1].StartsAt.UtcDateTime).ShouldBe(DateOnly.Parse(lastSlotDay)); // 10:00 Istanbul = 07:00 UTC
    }

    [Fact]
    public void No_slots_when_the_weekday_does_not_come_again_in_the_semester() =>
        SlotGenerator.Generate(Schedule(Weekday.MONDAY, "10:00", "11:00", 60), Now, new DateOnly(2026, 12, 11)).ShouldBeEmpty();

    [Theory]
    [InlineData("10:00", "11:00", 30, 2)]
    [InlineData("10:00", "10:10", 10, 1)]
    [InlineData("10:00", "10:15", 20, 0)]
    public void SlotsPerDay_counts_whole_slots(string start, string end, int minutes, int expected) =>
        SlotGenerator.SlotsPerDay(TimeOnly.Parse(start), TimeOnly.Parse(end), minutes).ShouldBe(expected);
}

public class ScheduleOverlapTests
{
    private static readonly OfficeHourSchedule Existing = new(Guid.NewGuid(), Guid.NewGuid(), ScheduleType.SUPPORT,
        Weekday.MONDAY, new TimeOnly(10, 0), new TimeOnly(12, 0), 30, "B-204", null);

    [Theory]
    [InlineData("09:00", "10:30", true)]   // overlaps the start
    [InlineData("11:00", "13:00", true)]   // overlaps the end
    [InlineData("10:30", "11:30", true)]   // nested
    [InlineData("09:00", "13:00", true)]   // covers it
    [InlineData("08:00", "10:00", false)]  // back to back before
    [InlineData("12:00", "13:00", false)]  // back to back after
    public void Same_day_ranges_overlap_only_when_they_share_time(string start, string end, bool expected) =>
        Existing.OverlapsWith(Weekday.MONDAY, TimeOnly.Parse(start), TimeOnly.Parse(end)).ShouldBe(expected);

    [Fact]
    public void Another_day_never_overlaps() =>
        Existing.OverlapsWith(Weekday.TUESDAY, new TimeOnly(10, 0), new TimeOnly(12, 0)).ShouldBeFalse();
}

public class ScheduleRuleTests
{
    [Theory]
    [InlineData(Roles.Instructor, ScheduleType.OFFICE_HOUR)]
    [InlineData(Roles.ResearchAssistant, ScheduleType.SUPPORT)]
    [InlineData(Roles.ResearchAssistant, ScheduleType.TRAINING)]
    public void Allowed_role_and_type_combinations_pass(string role, ScheduleType type) =>
        Should.NotThrow(() => OfficeHourService.EnsureRoleMayDefine(role, type));

    [Theory]
    [InlineData(Roles.Instructor, ScheduleType.SUPPORT)]
    [InlineData(Roles.Instructor, ScheduleType.TRAINING)]
    [InlineData(Roles.ResearchAssistant, ScheduleType.OFFICE_HOUR)]
    [InlineData(Roles.Student, ScheduleType.OFFICE_HOUR)]
    [InlineData(null, ScheduleType.SUPPORT)]
    public void Other_combinations_are_403_FORBIDDEN(string? role, ScheduleType type)
    {
        var ex = Should.Throw<DomainException>(() => OfficeHourService.EnsureRoleMayDefine(role, type));
        ex.Status.ShouldBe(403);
        ex.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    [Theory]
    [InlineData("12:00", "12:00")]
    [InlineData("12:00", "11:00")]
    public void End_not_after_start_is_400_INVALID_INTERVAL(string start, string end)
    {
        var ex = Should.Throw<DomainException>(() =>
            OfficeHourService.Validate(ScheduleType.OFFICE_HOUR, TimeOnly.Parse(start), TimeOnly.Parse(end), 30, null));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Fact]
    public void A_range_shorter_than_one_slot_is_400_VALIDATION_ERROR()
    {
        var ex = Should.Throw<DomainException>(() =>
            OfficeHourService.Validate(ScheduleType.OFFICE_HOUR, new TimeOnly(10, 0), new TimeOnly(10, 20), 30, null));
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void TRAINING_without_a_device_category_is_400_VALIDATION_ERROR(string? category)
    {
        var ex = Should.Throw<DomainException>(() =>
            OfficeHourService.Validate(ScheduleType.TRAINING, new TimeOnly(14, 0), new TimeOnly(16, 0), 30, category));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void TRAINING_with_a_device_category_is_valid() =>
        Should.NotThrow(() => OfficeHourService.Validate(ScheduleType.TRAINING,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 30, "Oscilloscope"));

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_future_free_slot_is_available() =>
        OfficeHourService.IsAvailable(Now.AddHours(1), null, busy: false, Now).ShouldBeTrue();

    [Fact]
    public void A_slot_that_has_started_is_not_available() =>
        OfficeHourService.IsAvailable(Now.AddMinutes(-10), null, busy: false, Now).ShouldBeFalse();

    [Fact]
    public void A_cancelled_slot_is_not_available() =>
        OfficeHourService.IsAvailable(Now.AddHours(1), Now.AddHours(-2), busy: false, Now).ShouldBeFalse();

    [Fact]
    public void A_booked_slot_is_not_available() =>
        OfficeHourService.IsAvailable(Now.AddHours(1), null, busy: true, Now).ShouldBeFalse();
}
