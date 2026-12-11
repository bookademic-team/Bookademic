using Bookademic.Booking.Core.Domain;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Booking;

/// <summary>US-06 (#10): interval and purpose rules of a new reservation, without a database.</summary>
public class ReservationRulesTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero); // 10:00 Istanbul

    [Fact]
    public void A_future_interval_is_valid() =>
        Should.NotThrow(() => ReservationRules.EnsureValidInterval(Now.AddHours(1), Now.AddHours(2), Now));

    [Fact]
    public void Starting_exactly_now_is_valid() =>
        Should.NotThrow(() => ReservationRules.EnsureValidInterval(Now, Now.AddHours(1), Now));

    [Theory]
    [InlineData(0)]   // end == start
    [InlineData(-30)] // end before start
    public void End_not_after_start_is_400_INVALID_INTERVAL(int endOffsetMinutes)
    {
        var start = Now.AddHours(1);
        var ex = Should.Throw<DomainException>(() =>
            ReservationRules.EnsureValidInterval(start, start.AddMinutes(endOffsetMinutes), Now));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Fact]
    public void Start_in_the_past_is_400_INVALID_INTERVAL()
    {
        var ex = Should.Throw<DomainException>(() =>
            ReservationRules.EnsureValidInterval(Now.AddMinutes(-1), Now.AddHours(1), Now));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    // ---- US-07 (#11): the exact boundaries of the interval rule (test-plan §3.1, NFR-REL-02) ----------

    [Fact]
    public void Start_one_tick_in_the_past_is_400_INVALID_INTERVAL()
    {
        var ex = Should.Throw<DomainException>(() =>
            ReservationRules.EnsureValidInterval(Now.AddTicks(-1), Now.AddHours(1), Now));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Fact]
    public void Start_one_minute_in_the_future_is_valid() =>
        Should.NotThrow(() => ReservationRules.EnsureValidInterval(Now.AddMinutes(1), Now.AddHours(1), Now));

    [Fact]
    public void End_one_tick_after_start_is_the_shortest_valid_interval() =>
        Should.NotThrow(() => ReservationRules.EnsureValidInterval(Now.AddHours(1), Now.AddHours(1).AddTicks(1), Now));

    [Fact]
    public void Interval_check_compares_instants_not_local_clock_times()
    {
        // 09:59 Istanbul (UTC+3) is one minute before Now (07:00 UTC = 10:00 Istanbul), even though 09:59 > 07:00.
        var start = new DateTimeOffset(2030, 1, 7, 9, 59, 0, TimeSpan.FromHours(3));
        var ex = Should.Throw<DomainException>(() => ReservationRules.EnsureValidInterval(start, start.AddHours(1), Now));

        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Thesis measurements ", "Thesis measurements")]
    public void A_blank_purpose_means_no_purpose(string? input, string? expected) =>
        ReservationRules.NormalizePurpose(input).ShouldBe(expected);

    [Fact]
    public void Period_is_half_open_in_UTC()
    {
        var local = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.FromHours(3)); // 10:00 Istanbul
        var r = new Reservation(Guid.NewGuid(), Bookademic.Booking.Contracts.ReservationKind.LAB, Guid.NewGuid(), Guid.NewGuid(),
            local, local.AddHours(1), null, Bookademic.Booking.Contracts.ReservationStatus.PENDING);

        r.Period.LowerBoundInfinite.ShouldBeFalse();
        r.Period.LowerBoundIsInclusive.ShouldBeTrue();
        r.Period.UpperBoundIsInclusive.ShouldBeFalse();
        r.StartsAt.ShouldBe(local);
        r.EndsAt.ShouldBe(local.AddHours(1));
        r.StartsAt.Offset.ShouldBe(TimeSpan.Zero);
    }
}
