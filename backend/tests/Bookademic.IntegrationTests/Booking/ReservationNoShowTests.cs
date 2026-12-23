using System.Net;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// ADR-0008: IBookingEngine.MarkNoShowAsync against a real PostgreSQL (002_add_no_show_status.sql).
/// The US-15 job calls it for APPROVED lab reservations that were never checked in; these tests call the
/// engine directly. Reservations are inserted with their creation history row, as in ReservationCancelTests.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReservationNoShowTests(ApiFactory api)
{
    private const string Url = "/api/v1/reservations";
    private static readonly DateTimeOffset Yesterday10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1).AddHours(7);
    private static readonly DateTimeOffset Tomorrow10 = Yesterday10.AddDays(2);

    private async Task<Guid> InsertAsync(Guid ownerId, ReservationStatus status, DateTimeOffset start,
        ReservationKind kind = ReservationKind.LAB, Guid? resourceId = null)
    {
        var reservation = new Reservation(Guid.NewGuid(), kind, resourceId ?? Guid.NewGuid(), ownerId,
            start, start.AddHours(1), "integration test", status);

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<T> WithEngineAsync<T>(Func<IBookingEngine, Task<T>> action)
    {
        await using var scope = api.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IBookingEngine>());
    }

    [Fact]
    public async Task A_past_APPROVED_lab_reservation_becomes_NO_SHOW_with_its_history_row()
    {
        var ownerId = Guid.NewGuid();
        var assistantId = Guid.NewGuid();
        var id = await InsertAsync(ownerId, ReservationStatus.APPROVED, Yesterday10);

        var result = await WithEngineAsync(e => e.MarkNoShowAsync(id, assistantId, null));
        result.Status.ShouldBe(ReservationStatus.NO_SHOW);

        // Visible through the API exactly like the other statuses (OpenAPI ReservationStatus enum).
        var response = await api.CreateClientAs(Roles.Student, ownerId).GetAsync($"{Url}/{id}/history");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var last = doc.RootElement.EnumerateArray().Last();
        last.GetProperty("from").GetString().ShouldBe("APPROVED");
        last.GetProperty("to").GetString().ShouldBe("NO_SHOW");
        last.GetProperty("changedBy").GetGuid().ShouldBe(assistantId);
        last.GetProperty("reason").GetString().ShouldBe("No-show: not checked in");
    }

    [Fact]
    public async Task A_no_show_frees_the_device_for_the_same_interval()
    {
        var resourceId = Guid.NewGuid();
        var id = await InsertAsync(Guid.NewGuid(), ReservationStatus.APPROVED, Yesterday10, resourceId: resourceId);
        await WithEngineAsync(e => e.MarkNoShowAsync(id, Guid.NewGuid(), "Student did not come"));

        // NO_SHOW is not an active status, so the EXCLUDE constraint lets the same range be booked again.
        await Should.NotThrowAsync(() =>
            InsertAsync(Guid.NewGuid(), ReservationStatus.APPROVED, Yesterday10, resourceId: resourceId));
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.CHECKED_IN)]
    [InlineData(ReservationStatus.COMPLETED)]
    [InlineData(ReservationStatus.CANCELLED)]
    public async Task Only_APPROVED_can_become_NO_SHOW(ReservationStatus status)
    {
        var id = await InsertAsync(Guid.NewGuid(), status, Yesterday10);

        var ex = await Should.ThrowAsync<DomainException>(() =>
            WithEngineAsync(e => e.MarkNoShowAsync(id, Guid.NewGuid(), null)));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task A_reservation_that_has_not_started_or_an_appointment_is_409()
    {
        var future = await InsertAsync(Guid.NewGuid(), ReservationStatus.APPROVED, Tomorrow10);
        var appointment = await InsertAsync(Guid.NewGuid(), ReservationStatus.APPROVED, Yesterday10, ReservationKind.APPOINTMENT);

        foreach (var id in new[] { future, appointment })
        {
            var ex = await Should.ThrowAsync<DomainException>(() =>
                WithEngineAsync(e => e.MarkNoShowAsync(id, Guid.NewGuid(), null)));
            ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);

            await using var scope = api.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            (await db.Reservations.Where(r => r.Id == id).Select(r => r.Status).SingleAsync()).ShouldBe(ReservationStatus.APPROVED);
        }
    }

    [Fact]
    public async Task Missing_reservation_is_404() =>
        (await Should.ThrowAsync<DomainException>(() =>
            WithEngineAsync(e => e.MarkNoShowAsync(Guid.NewGuid(), Guid.NewGuid(), null)))).Status.ShouldBe(404);
}
