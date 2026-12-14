using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.OfficeHours;

// US-18 (#22) – topic boundaries (test plan §3.2) and the Istanbul day of the daily limit (SRS C5).
public class TopicValidationTests
{
    [Theory]
    [InlineData(10)]
    [InlineData(250)]
    [InlineData(500)]
    public void Topic_of_10_to_500_characters_is_accepted(int length) =>
        AppointmentService.ValidateTopic(new string('x', length)).Length.ShouldBe(length);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("          ")]
    [InlineData("123456789")]
    public void Missing_blank_or_short_topic_is_VALIDATION_ERROR(string? topic)
    {
        var ex = Should.Throw<DomainException>(() => AppointmentService.ValidateTopic(topic));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void Topic_of_501_characters_is_VALIDATION_ERROR() =>
        Should.Throw<DomainException>(() => AppointmentService.ValidateTopic(new string('x', 501)))
            .Code.ShouldBe(ErrorCodes.ValidationError);

    [Fact]
    public void Spaces_around_the_topic_are_removed_and_not_counted()
    {
        AppointmentService.ValidateTopic("   my topic here   ").ShouldBe("my topic here");
        Should.Throw<DomainException>(() => AppointmentService.ValidateTopic("   short    "));
    }
}

public class IstanbulDayTests
{
    [Fact]
    public void Day_runs_from_Istanbul_midnight_to_midnight_in_UTC()
    {
        // 9 Dec 2026 10:00 Istanbul = 07:00 UTC; the Istanbul day is 8 Dec 21:00 UTC → 9 Dec 21:00 UTC.
        var (start, end) = DailyAppointmentLimitPolicy.IstanbulDay(new DateTimeOffset(2026, 12, 9, 7, 0, 0, TimeSpan.Zero));
        start.ShouldBe(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero));
        end.ShouldBe(new DateTimeOffset(2026, 12, 9, 21, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Half_past_eleven_and_half_past_midnight_are_different_days()
    {
        var lateEvening = new DateTimeOffset(2026, 12, 9, 20, 30, 0, TimeSpan.Zero);  // 23:30 Istanbul, 9 Dec
        var afterMidnight = new DateTimeOffset(2026, 12, 9, 21, 30, 0, TimeSpan.Zero); // 00:30 Istanbul, 10 Dec

        var (_, endOfFirstDay) = DailyAppointmentLimitPolicy.IstanbulDay(lateEvening);
        var (startOfSecondDay, _) = DailyAppointmentLimitPolicy.IstanbulDay(afterMidnight);

        endOfFirstDay.ShouldBe(startOfSecondDay);
        afterMidnight.ShouldBeGreaterThanOrEqualTo(endOfFirstDay);
    }

    [Fact]
    public void Early_morning_Istanbul_is_still_the_previous_UTC_date_but_the_same_Istanbul_day()
    {
        // 02:59 Istanbul on 10 Dec = 23:59 UTC on 9 Dec (test plan §3.1a)
        var (start, _) = DailyAppointmentLimitPolicy.IstanbulDay(new DateTimeOffset(2026, 12, 9, 23, 59, 0, TimeSpan.Zero));
        start.ShouldBe(new DateTimeOffset(2026, 12, 9, 21, 0, 0, TimeSpan.Zero));
    }
}
