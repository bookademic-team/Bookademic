using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Booking.Core.Controllers;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Booking;

/// <summary>
/// US-09 (#13): the rules of CancelAsync that need no database.
/// The full flow (403, 404, history, freed interval) is tested against PostgreSQL in
/// IntegrationTests/Booking/ReservationCancelTests.
/// </summary>
public class BookingEngineCancelTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    // ---- start-time window ----------------------------------------------------------------------------

    [Theory]
    [InlineData(60 * 24)]   // tomorrow
    [InlineData(60)]        // in one hour
    [InlineData(1)]         // in one minute
    public void Before_the_start_it_can_be_cancelled(int minutesBeforeStart) =>
        Should.NotThrow(() => BookingEngine.EnsureNotStarted(Now.AddMinutes(minutesBeforeStart), Now));

    [Fact]
    public void One_second_before_the_start_it_can_still_be_cancelled() =>
        Should.NotThrow(() => BookingEngine.EnsureNotStarted(Now.AddSeconds(1), Now));

    [Theory]
    [InlineData(0)]         // exactly at the start
    [InlineData(-1)]        // one minute after the start
    [InlineData(-60 * 24)]  // yesterday
    public void At_or_after_the_start_it_is_409_CANCELLATION_WINDOW_PASSED(int minutesBeforeStart)
    {
        var ex = Should.Throw<DomainException>(() => BookingEngine.EnsureNotStarted(Now.AddMinutes(minutesBeforeStart), Now));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.CancellationWindowPassed);
    }

    [Fact]
    public void The_time_zone_of_the_values_does_not_change_the_result()
    {
        // 10:00 in Istanbul (UTC+3) is 07:00 UTC = Now, so the booking has just started.
        var startInIstanbul = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.FromHours(3));

        Should.Throw<DomainException>(() => BookingEngine.EnsureNotStarted(startInIstanbul, Now))
            .Code.ShouldBe(ErrorCodes.CancellationWindowPassed);
    }

    // ---- reason ---------------------------------------------------------------------------------------

    [Fact]
    public async Task A_reason_longer_than_500_characters_is_rejected_before_the_database()
    {
        // The DbContext points to a server that does not exist; a call that reached the database would fail differently.
        var db = new BookingDbContext(new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql("Host=database-not-used;Timeout=1").Options);
        var engine = new BookingEngine(db, [], new NoEvents(), new FakeTimeProvider(Now));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            engine.CancelAsync(Guid.NewGuid(), Guid.NewGuid(), Cause.USER, new string('x', 501)));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void A_blank_reason_is_stored_as_no_reason_and_others_are_trimmed()
    {
        ReservationRules.NormalizeReason("   ").ShouldBeNull();
        ReservationRules.NormalizeReason("  exam  ").ShouldBe("exam");
    }

    // ---- request body ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("I have an exam", true)]
    public void The_reason_is_optional(string? reason, bool valid) =>
        IsValid(new OptionalReasonRequest { Reason = reason }).ShouldBe(valid);

    [Fact]
    public void A_reason_of_500_characters_is_valid_and_501_is_not()
    {
        IsValid(new OptionalReasonRequest { Reason = new string('x', 500) }).ShouldBeTrue();
        IsValid(new OptionalReasonRequest { Reason = new string('x', 501) }).ShouldBeFalse();
    }

    // ---- state machine (FR-M2-08) used by cancel --------------------------------------------------------

    [Theory]
    [InlineData(ReservationStatus.PENDING, true)]
    [InlineData(ReservationStatus.APPROVED, true)]
    [InlineData(ReservationStatus.CHECKED_IN, false)]
    [InlineData(ReservationStatus.REJECTED, false)]
    [InlineData(ReservationStatus.CANCELLED, false)]
    [InlineData(ReservationStatus.COMPLETED, false)]
    public void Only_PENDING_and_APPROVED_can_become_CANCELLED(ReservationStatus from, bool allowed) =>
        Reservation.CanMove(from, ReservationStatus.CANCELLED).ShouldBe(allowed);

    private static bool IsValid(object model) =>
        Validator.TryValidateObject(model, new ValidationContext(model), [], validateAllProperties: true);

    private sealed class NoEvents : IEventPublisher
    {
        public Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull => Task.CompletedTask;
    }
}
