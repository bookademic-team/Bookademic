using Bookademic.Booking.Contracts;
using Bookademic.SharedKernel.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-07 (#11), FR-M2-06, NFR-REL-02, test-plan §3.1: the conflict rule of IBookingEngine.CreateAsync against a real PostgreSQL.
/// The existing active reservation is always 10:00–11:00 Istanbul (tomorrow); intervals are half-open [start, end).
/// The engine is called directly (same code path as POST /reservations, without HTTP).
/// </summary>
[Collection(ApiCollection.Name)]
public class ConflictMatrixTests(ApiFactory api)
{
    private static readonly DateTimeOffset Ten = BookingTestData.Tomorrow10;
    private readonly BookingTestData _data = new(api);

    private async Task<ReservationSnapshot> CreateAsync(Guid resourceId, DateTimeOffset start, DateTimeOffset end)
    {
        var studentId = await _data.NewEligibleStudentAsync();
        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        return await engine.CreateAsync(BookingTestData.LabRequest(resourceId, studentId, start, end));
    }

    private static void ShouldBeSlotUnavailable(DomainException ex)
    {
        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.SlotUnavailable);
    }

    [Theory]
    [InlineData("identical 10:00-11:00", 0, 60, true)]
    [InlineData("partial left 09:30-10:30", -30, 30, true)]
    [InlineData("partial right 10:30-11:30", 30, 90, true)]
    [InlineData("nested inside 10:15-10:45", 15, 45, true)]
    [InlineData("enclosing 09:00-12:00", -60, 120, true)]
    [InlineData("same start, longer 10:00-12:00", 0, 120, true)]
    [InlineData("same end, earlier 09:00-11:00", -60, 60, true)]
    [InlineData("one minute overlap 10:59-12:00", 59, 120, true)]
    [InlineData("back to back before 09:00-10:00", -60, 0, false)]
    [InlineData("back to back after 11:00-12:00", 60, 120, false)]
    [InlineData("gap after 11:01-12:00", 61, 120, false)]
    public async Task New_interval_against_an_active_10_to_11(string @case, int startMinutes, int endMinutes, bool conflicts)
    {
        _ = @case; // only for the test name in the report
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten, Ten.AddHours(1), ReservationStatus.PENDING);

        var create = CreateAsync(resourceId, Ten.AddMinutes(startMinutes), Ten.AddMinutes(endMinutes));

        if (conflicts)
        {
            ShouldBeSlotUnavailable(await Should.ThrowAsync<DomainException>(() => create));
            (await _data.CountReservationsAsync(resourceId)).ShouldBe(1); // nothing was written
        }
        else
        {
            (await create).Status.ShouldBe(ReservationStatus.PENDING);
            (await _data.CountReservationsAsync(resourceId)).ShouldBe(2);
        }
        (await _data.CountOverlappingActivePairsAsync(resourceId)).ShouldBe(0);
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.CHECKED_IN)]
    public async Task An_active_reservation_blocks_the_interval(ReservationStatus status)
    {
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten, Ten.AddHours(1), status);

        ShouldBeSlotUnavailable(await Should.ThrowAsync<DomainException>(() => CreateAsync(resourceId, Ten, Ten.AddHours(1))));
    }

    [Theory]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task A_released_interval_can_be_booked_again(ReservationStatus status)
    {
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten, Ten.AddHours(1), status);

        var created = await CreateAsync(resourceId, Ten, Ten.AddHours(1));

        created.Status.ShouldBe(ReservationStatus.PENDING);
        created.StartsAt.ShouldBe(Ten);
        created.EndsAt.ShouldBe(Ten.AddHours(1));
    }

    [Fact]
    public async Task The_same_interval_on_another_resource_is_fine()
    {
        var booked = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(booked, Ten, Ten.AddHours(1), ReservationStatus.APPROVED);
        var other = await _data.NewResourceAsync();

        (await CreateAsync(other, Ten, Ten.AddHours(1))).ResourceId.ShouldBe(other);
    }

    [Fact]
    public async Task Filling_the_gap_between_two_bookings_exactly_is_fine()
    {
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten.AddHours(-1), Ten, ReservationStatus.APPROVED);       // 09:00–10:00
        await _data.InsertReservationAsync(resourceId, Ten.AddHours(1), Ten.AddHours(2), ReservationStatus.PENDING); // 11:00–12:00

        (await CreateAsync(resourceId, Ten, Ten.AddHours(1))).Status.ShouldBe(ReservationStatus.PENDING);           // 10:00–11:00
        (await _data.CountOverlappingActivePairsAsync(resourceId)).ShouldBe(0);
    }

    [Fact]
    public async Task Interval_check_runs_before_the_conflict_check()
    {
        // FR-M2-06 order: a reversed interval on a busy slot is 400 INVALID_INTERVAL, not 409.
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten, Ten.AddHours(1), ReservationStatus.PENDING);

        var ex = await Should.ThrowAsync<DomainException>(() => CreateAsync(resourceId, Ten.AddHours(1), Ten));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Fact]
    public async Task Eligibility_runs_before_the_conflict_check()
    {
        // FR-M2-06 order: a student without approval on a busy slot gets 403, not 409.
        var resourceId = await _data.NewResourceAsync();
        await _data.InsertReservationAsync(resourceId, Ten, Ten.AddHours(1), ReservationStatus.PENDING);

        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        var ex = await Should.ThrowAsync<DomainException>(() =>
            engine.CreateAsync(BookingTestData.LabRequest(resourceId, Guid.NewGuid(), Ten, Ten.AddHours(1))));
        ex.Status.ShouldBe(403);
        ex.Code.ShouldBe(ErrorCodes.LabApprovalRequired);
    }
}
