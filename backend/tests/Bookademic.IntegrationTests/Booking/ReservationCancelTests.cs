using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-09 (#13): POST /reservations/{id}/cancel against a real PostgreSQL.
/// Acceptance criteria: cancel before the start time, otherwise 409 CANCELLATION_WINDOW_PASSED; another user's
/// booking → 403; the status becomes CANCELLED and the interval or slot is free immediately.
/// Reservations are inserted directly (with their creation history row), as in ReservationApprovalTests,
/// so these tests do not depend on the US-06 eligibility data. Each test uses its own resource and owner.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReservationCancelTests(ApiFactory api)
{
    private const string Url = "/api/v1/reservations";
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await JsonOf(response)).GetProperty("code").GetString().ShouldBe(code);
    }

    /// <summary>A reservation as POST /reservations (or US-18) would write it: the row plus its null → status history row.</summary>
    private async Task<Guid> InsertAsync(Guid ownerId, ReservationStatus status = ReservationStatus.APPROVED,
        ReservationKind kind = ReservationKind.LAB, Guid? resourceId = null, DateTimeOffset? start = null)
    {
        var from = start ?? Tomorrow10;
        var reservation = new Reservation(Guid.NewGuid(), kind, resourceId ?? Guid.NewGuid(), ownerId,
            from, from.AddHours(1), "integration test", status);

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<ReservationStatus> StatusInDatabaseAsync(Guid id)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        return await db.Reservations.Where(r => r.Id == id).Select(r => r.Status).SingleAsync();
    }

    // ---- happy path ----------------------------------------------------------------------------------

    [Theory]
    [InlineData(ReservationKind.LAB, ReservationStatus.PENDING)]
    [InlineData(ReservationKind.LAB, ReservationStatus.APPROVED)]
    [InlineData(ReservationKind.APPOINTMENT, ReservationStatus.APPROVED)]
    public async Task Owner_cancels_before_the_start_200_CANCELLED(ReservationKind kind, ReservationStatus status)
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId, status, kind);

        var response = await api.CreateClientAs(Roles.Student, ownerId).PostAsync($"{Url}/{id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("id").GetGuid().ShouldBe(id);
        body.GetProperty("status").GetString().ShouldBe("CANCELLED");
        (await StatusInDatabaseAsync(id)).ShouldBe(ReservationStatus.CANCELLED);
    }

    [Fact]
    public async Task An_empty_JSON_body_is_accepted_like_no_body()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);

        var response = await api.CreateClientAs(Roles.Student, ownerId).PostAsJsonAsync($"{Url}/{id}/cancel", new { });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_interval_is_free_again_at_once()
    {
        var ownerId = Guid.NewGuid();
        var resourceId = Guid.NewGuid();
        var id = await InsertAsync(ownerId, resourceId: resourceId);

        (await api.CreateClientAs(Roles.Student, ownerId).PostAsync($"{Url}/{id}/cancel", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        // A new active reservation for exactly the same resource and interval. Before the cancel the
        // EXCLUDE constraint would reject it (23P01); now the cancelled row is outside the constraint.
        var otherStudent = Guid.NewGuid();
        var secondId = await InsertAsync(otherStudent, ReservationStatus.PENDING, resourceId: resourceId);
        (await StatusInDatabaseAsync(secondId)).ShouldBe(ReservationStatus.PENDING);
    }

    [Fact]
    public async Task The_cancellation_and_its_reason_are_in_the_history()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);
        var client = api.CreateClientAs(Roles.Student, ownerId);

        (await client.PostAsJsonAsync($"{Url}/{id}/cancel", new { reason = "  I have an exam at that time  " }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var history = await JsonOf(await client.GetAsync($"{Url}/{id}/history"));
        history.GetArrayLength().ShouldBe(2);
        var last = history[1];
        last.GetProperty("from").GetString().ShouldBe("APPROVED");
        last.GetProperty("to").GetString().ShouldBe("CANCELLED");
        last.GetProperty("changedBy").GetGuid().ShouldBe(ownerId);
        last.GetProperty("reason").GetString().ShouldBe("I have an exam at that time");
    }

    // ---- errors --------------------------------------------------------------------------------------

    [Fact]
    public async Task Another_users_booking_is_403_FORBIDDEN_and_stays_unchanged()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);

        var response = await api.CreateClientAs(Roles.Student, Guid.NewGuid()).PostAsync($"{Url}/{id}/cancel", null);

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        (await StatusInDatabaseAsync(id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Theory]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Admin)]
    public async Task Staff_cannot_cancel_a_students_booking_403(string role)
    {
        var id = await InsertAsync(Guid.NewGuid());

        var response = await api.CreateClientAs(role).PostAsync($"{Url}/{id}/cancel", null);

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task A_booking_that_has_already_started_is_409_CANCELLATION_WINDOW_PASSED()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId, start: DateTimeOffset.UtcNow.AddMinutes(-1));

        var response = await api.CreateClientAs(Roles.Student, ownerId).PostAsync($"{Url}/{id}/cancel", null);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "CANCELLATION_WINDOW_PASSED");
        (await StatusInDatabaseAsync(id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Theory]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CHECKED_IN)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task Only_PENDING_or_APPROVED_can_be_cancelled_409_INVALID_STATE_TRANSITION(ReservationStatus status)
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId, status);

        var response = await api.CreateClientAs(Roles.Student, ownerId).PostAsync($"{Url}/{id}/cancel", null);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        (await StatusInDatabaseAsync(id)).ShouldBe(status);
    }

    [Fact]
    public async Task Cancelling_twice_is_409_the_second_time()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);
        var client = api.CreateClientAs(Roles.Student, ownerId);

        (await client.PostAsync($"{Url}/{id}/cancel", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblem(await client.PostAsync($"{Url}/{id}/cancel", null), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task Unknown_reservation_is_404_NOT_FOUND()
    {
        var response = await api.CreateClientAs(Roles.Student).PostAsync($"{Url}/{Guid.NewGuid()}/cancel", null);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_reason_longer_than_500_characters_is_400_VALIDATION_ERROR()
    {
        var ownerId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);

        var response = await api.CreateClientAs(Roles.Student, ownerId)
            .PostAsJsonAsync($"{Url}/{id}/cancel", new { reason = new string('x', 501) });

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        (await StatusInDatabaseAsync(id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var id = await InsertAsync(Guid.NewGuid());

        var response = await api.CreateClient().PostAsync($"{Url}/{id}/cancel", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
