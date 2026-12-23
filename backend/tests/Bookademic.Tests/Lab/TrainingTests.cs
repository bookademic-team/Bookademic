using Bookademic.Booking.Contracts;
using Bookademic.Lab.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Time;

namespace Bookademic.Tests.Lab;

/// <summary>US-14 (#18): training rules and the semester end date without a database.</summary>
public class TrainingRulesTests
{
    private static readonly Guid Assistant = Guid.NewGuid();

    [Fact]
    public void Own_training_appointment_with_a_category_is_allowed() =>
        Should.NotThrow(() => TrainingRules.EnsureCanRecord(ScheduleType.TRAINING, Assistant, "Oscilloscope", Assistant));

    [Theory]
    [InlineData(ScheduleType.OFFICE_HOUR)]
    [InlineData(ScheduleType.SUPPORT)]
    public void Another_schedule_type_is_400_NOT_A_TRAINING_APPOINTMENT(ScheduleType type)
    {
        var e = Should.Throw<DomainException>(() => TrainingRules.EnsureCanRecord(type, Assistant, null, Assistant));
        e.Status.ShouldBe(400);
        e.Code.ShouldBe(ErrorCodes.NotATrainingAppointment);
    }

    [Fact]
    public void A_training_without_a_device_category_is_400() =>
        Should.Throw<DomainException>(() => TrainingRules.EnsureCanRecord(ScheduleType.TRAINING, Assistant, " ", Assistant))
            .Code.ShouldBe(ErrorCodes.NotATrainingAppointment);

    [Fact]
    public void A_training_of_another_research_assistant_is_403()
    {
        var e = Should.Throw<DomainException>(() =>
            TrainingRules.EnsureCanRecord(ScheduleType.TRAINING, Guid.NewGuid(), "Oscilloscope", Assistant));
        e.Status.ShouldBe(403);
        e.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public void An_approved_or_completed_training_that_has_started_can_be_recorded(ReservationStatus status)
    {
        Should.NotThrow(() => TrainingRules.EnsureMeetingTookPlace(status, Now.AddHours(-1), Now));
        Should.NotThrow(() => TrainingRules.EnsureMeetingTookPlace(status, Now, Now));   // starts right now
    }

    [Fact]
    public void A_training_that_has_not_started_yet_is_409()
    {
        var e = Should.Throw<DomainException>(() =>
            TrainingRules.EnsureMeetingTookPlace(ReservationStatus.APPROVED, Now.AddDays(7), Now));
        e.Status.ShouldBe(409);
        e.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    public void A_training_that_did_not_take_place_is_409(ReservationStatus status)
    {
        var e = Should.Throw<DomainException>(() => TrainingRules.EnsureMeetingTookPlace(status, Now.AddHours(-1), Now));
        e.Status.ShouldBe(409);
        e.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }
}

public class SemesterEndTests
{
    [Fact]
    public void The_configured_end_date_is_used() =>
        SemesterEnd.For(new DateOnly(2026, 12, 10), "2027-01-22").ShouldBe(new DateOnly(2027, 1, 22));

    [Fact]
    public void The_configured_end_date_is_used_on_that_day() =>
        SemesterEnd.For(new DateOnly(2027, 1, 22), "2027-01-22").ShouldBe(new DateOnly(2027, 1, 22));

    [Theory]
    [InlineData("2026-12-10", "2027-01-31")]  // fall semester
    [InlineData("2027-01-15", "2027-01-31")]  // still fall
    [InlineData("2027-03-01", "2027-06-30")]  // spring
    [InlineData("2027-06-30", "2027-06-30")]
    [InlineData("2027-07-15", "2028-01-31")]  // summer: the coming fall semester
    public void Without_a_usable_configuration_the_usual_semester_end_is_used(string today, string expected)
    {
        var day = DateOnly.Parse(today);
        SemesterEnd.For(day, null).ShouldBe(DateOnly.Parse(expected));
        SemesterEnd.For(day, "not a date").ShouldBe(DateOnly.Parse(expected));
        SemesterEnd.For(day, "2020-01-31").ShouldBe(DateOnly.Parse(expected));  // configured but already over
    }
}
