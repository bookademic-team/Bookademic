using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Booking;

/// <summary>
/// ADR-0008: the rules of MarkNoShowAsync that need no database.
/// The full flow (history row, freed interval, CHECK constraint) is tested against PostgreSQL in
/// IntegrationTests/Booking/ReservationNoShowTests.
/// </summary>
public class BookingEngineNoShowTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0)]          // exactly at the start
    [InlineData(-30)]        // during the reservation
    [InlineData(-60 * 24)]   // yesterday (the job runs after the end)
    public void A_started_lab_reservation_can_be_a_no_show(int minutesBeforeStart) =>
        Should.NotThrow(() => BookingEngine.EnsureCanBeNoShow(ReservationKind.LAB, Now.AddMinutes(minutesBeforeStart), Now));

    [Theory]
    [InlineData(1)]
    [InlineData(60 * 24)]
    public void Before_the_start_it_is_409_INVALID_STATE_TRANSITION(int minutesBeforeStart)
    {
        var ex = Should.Throw<DomainException>(() =>
            BookingEngine.EnsureCanBeNoShow(ReservationKind.LAB, Now.AddMinutes(minutesBeforeStart), Now));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void An_appointment_is_never_a_no_show()
    {
        var ex = Should.Throw<DomainException>(() =>
            BookingEngine.EnsureCanBeNoShow(ReservationKind.APPOINTMENT, Now.AddHours(-2), Now));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task A_reason_longer_than_500_characters_is_rejected_before_the_database()
    {
        // The DbContext points to a server that does not exist; a call that reached the database would fail differently.
        var db = new BookingDbContext(new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql("Host=database-not-used;Timeout=1").Options);
        var engine = new BookingEngine(db, [], new NoEvents(), new FakeTimeProvider(Now));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            engine.MarkNoShowAsync(Guid.NewGuid(), Guid.NewGuid(), new string('x', 501)));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    private sealed class NoEvents : IEventPublisher
    {
        public Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull => Task.CompletedTask;
    }
}
