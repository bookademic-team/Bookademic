using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-08 (#12): approval queue, approve, reject, history and CompleteAsync against a real PostgreSQL.
/// Every acceptance criterion of the backlog has at least one test here (DoD).
/// Pending reservations are inserted directly (with their creation history row), so these tests do not
/// depend on the US-06 eligibility data. Each test uses its own resource and student.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReservationApprovalTests(ApiFactory api)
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

    /// <summary>A reservation as POST /reservations would write it: the row plus its null → status history row.</summary>
    private async Task<Guid> InsertAsync(Guid? ownerId = null, ReservationStatus status = ReservationStatus.PENDING,
        ReservationKind kind = ReservationKind.LAB, Guid? resourceId = null, DateTimeOffset? start = null)
    {
        var owner = ownerId ?? Guid.NewGuid();
        var from = start ?? Tomorrow10;
        var reservation = new Reservation(Guid.NewGuid(), kind, resourceId ?? Guid.NewGuid(), owner,
            from, from.AddHours(1), "integration test", status);

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, owner, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private static object Reason(string reason) => new { reason };

    // ---- approve -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Admin)]
    public async Task Lab_manager_approves_a_PENDING_request_200_APPROVED(string role)
    {
        var id = await InsertAsync();

        var response = await api.CreateClientAs(role).PostAsync($"{Url}/{id}/approve", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("id").GetGuid().ShouldBe(id);
        body.GetProperty("status").GetString().ShouldBe("APPROVED");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Secretary)]
    public async Task Other_roles_cannot_approve_or_reject_403(string role)
    {
        var id = await InsertAsync();
        var client = api.CreateClientAs(role);

        await ShouldBeProblem(await client.PostAsync($"{Url}/{id}/approve", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{id}/reject", Reason("Not allowed")), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task Only_PENDING_can_be_approved_or_rejected_409_INVALID_STATE_TRANSITION(ReservationStatus status)
    {
        var id = await InsertAsync(status: status);
        var client = api.CreateClientAs(Roles.ResearchAssistant);

        await ShouldBeProblem(await client.PostAsync($"{Url}/{id}/approve", null), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{id}/reject", Reason("Too late now")), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task Unknown_reservation_is_404()
    {
        var client = api.CreateClientAs(Roles.ResearchAssistant);
        await ShouldBeProblem(await client.PostAsync($"{Url}/{Guid.NewGuid()}/approve", null), HttpStatusCode.NotFound, "NOT_FOUND");
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/reject", Reason("Unknown id")), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---- reject ------------------------------------------------------------------------------------

    [Fact]
    public async Task Reject_with_a_reason_is_200_REJECTED_and_frees_the_interval()
    {
        var resourceId = Guid.NewGuid();
        var id = await InsertAsync(resourceId: resourceId);

        var response = await api.CreateClientAs(Roles.ResearchAssistant)
            .PostAsJsonAsync($"{Url}/{id}/reject", Reason("  Device is reserved for a course  "));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("status").GetString().ShouldBe("REJECTED");
        // A REJECTED reservation is no longer active, so the same interval can be booked again (EXCLUDE ignores it).
        await Should.NotThrowAsync(() => InsertAsync(resourceId: resourceId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abcd")]
    [InlineData("      ")]   // blank: [Required] rejects whitespace-only text
    public async Task Reason_shorter_than_5_characters_is_400_VALIDATION_ERROR(string reason)
    {
        var id = await InsertAsync();
        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync($"{Url}/{id}/reject", Reason(reason));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Reason_longer_than_500_characters_or_missing_is_400_VALIDATION_ERROR()
    {
        var id = await InsertAsync();
        var client = api.CreateClientAs(Roles.ResearchAssistant);
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{id}/reject", Reason(new string('x', 501))), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{id}/reject", new { }), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Approve_and_reject_at_the_same_time_one_wins_the_other_gets_409()
    {
        var id = await InsertAsync();
        var first = api.CreateClientAs(Roles.ResearchAssistant);
        var second = api.CreateClientAs(Roles.Admin);

        var responses = await Task.WhenAll(
            first.PostAsync($"{Url}/{id}/approve", null),
            second.PostAsJsonAsync($"{Url}/{id}/reject", Reason("Course booking")));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        await ShouldBeProblem(responses.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");

        // Exactly one transition was written after the creation row.
        var history = await JsonOf(await first.GetAsync($"{Url}/{id}/history"));
        history.GetArrayLength().ShouldBe(2);
    }

    // ---- history -----------------------------------------------------------------------------------

    [Fact]
    public async Task Every_transition_is_in_the_history_oldest_first()
    {
        var ownerId = Guid.NewGuid();
        var assistantId = Guid.NewGuid();
        var id = await InsertAsync(ownerId);
        (await api.CreateClientAs(Roles.ResearchAssistant, assistantId).PostAsJsonAsync($"{Url}/{id}/reject", Reason("Device is booked for a course")))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await api.CreateClientAs(Roles.Student, ownerId).GetAsync($"{Url}/{id}/history");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = (await JsonOf(response)).EnumerateArray().ToArray();
        rows.Length.ShouldBe(2);
        rows[0].GetProperty("from").ValueKind.ShouldBe(JsonValueKind.Null);
        rows[0].GetProperty("to").GetString().ShouldBe("PENDING");
        rows[0].GetProperty("changedBy").GetGuid().ShouldBe(ownerId);
        rows[1].GetProperty("from").GetString().ShouldBe("PENDING");
        rows[1].GetProperty("to").GetString().ShouldBe("REJECTED");
        rows[1].GetProperty("changedBy").GetGuid().ShouldBe(assistantId);
        rows[1].GetProperty("reason").GetString().ShouldBe("Device is booked for a course");
        rows[1].GetProperty("changedAt").GetDateTimeOffset().ShouldBeGreaterThanOrEqualTo(rows[0].GetProperty("changedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task History_of_another_students_reservation_is_403_unknown_is_404()
    {
        var id = await InsertAsync();
        var stranger = api.CreateClientAs(Roles.Student);

        await ShouldBeProblem(await stranger.GetAsync($"{Url}/{id}/history"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ShouldBeProblem(await stranger.GetAsync($"{Url}/{Guid.NewGuid()}/history"), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---- GET /reservations -------------------------------------------------------------------------

    [Fact]
    public async Task Approval_queue_shows_pending_LAB_requests_to_a_research_assistant()
    {
        var pending = await InsertAsync();
        var approved = await InsertAsync(status: ReservationStatus.APPROVED);
        var appointment = await InsertAsync(kind: ReservationKind.APPOINTMENT, status: ReservationStatus.PENDING);

        var response = await api.CreateClientAs(Roles.ResearchAssistant).GetAsync($"{Url}?kind=LAB&status=PENDING");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = (await JsonOf(response)).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        ids.ShouldContain(pending);
        ids.ShouldNotContain(approved);
        ids.ShouldNotContain(appointment);
    }

    [Fact]
    public async Task A_student_sees_only_own_reservations_ordered_by_start()
    {
        var studentId = Guid.NewGuid();
        var later = await InsertAsync(studentId, start: Tomorrow10.AddHours(3));
        var earlier = await InsertAsync(studentId, start: Tomorrow10);
        var appointment = await InsertAsync(studentId, ReservationStatus.APPROVED, ReservationKind.APPOINTMENT, start: Tomorrow10.AddHours(1));
        await InsertAsync(); // someone else's

        var response = await api.CreateClientAs(Roles.Student, studentId).GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = (await JsonOf(response)).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        ids.ShouldBe(new[] { earlier, appointment, later });
    }

    [Fact]
    public async Task From_and_to_keep_reservations_that_overlap_the_window()
    {
        var studentId = Guid.NewGuid();
        var inside = await InsertAsync(studentId, start: Tomorrow10.AddDays(1));             // day +2, 10:00–11:00
        var before = await InsertAsync(studentId, start: Tomorrow10);                        // day +1
        var after = await InsertAsync(studentId, start: Tomorrow10.AddDays(3));              // day +4
        var from = Uri.EscapeDataString(Tomorrow10.AddDays(1).AddMinutes(30).ToString("O")); // starts inside "inside"
        var to = Uri.EscapeDataString(Tomorrow10.AddDays(2).ToString("O"));

        var response = await api.CreateClientAs(Roles.Student, studentId).GetAsync($"{Url}?from={from}&to={to}");

        var ids = (await JsonOf(response)).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        ids.ShouldBe(new[] { inside });
        ids.ShouldNotContain(before);
        ids.ShouldNotContain(after);
    }

    [Fact]
    public async Task Invalid_filters_are_400()
    {
        var client = api.CreateClientAs(Roles.ResearchAssistant);
        var t = Uri.EscapeDataString(Tomorrow10.ToString("O"));

        await ShouldBeProblem(await client.GetAsync($"{Url}?from={t}&to={t}"), HttpStatusCode.BadRequest, "INVALID_INTERVAL");
        (await client.GetAsync($"{Url}?status=WAITING")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("status=7")]
    [InlineData("status=-1")]
    [InlineData("kind=9")]
    public async Task An_undefined_numeric_enum_value_is_400_VALIDATION_ERROR(string query)
    {
        var response = await api.CreateClientAs(Roles.ResearchAssistant).GetAsync($"{Url}?{query}");
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_defined_numeric_enum_value_is_400_too_only_names_are_accepted()
    {
        // R3 (Sprint 3 retro): enums are bound only by name, as in the OpenAPI contract (StrictEnumBinding).
        var response = await api.CreateClientAs(Roles.ResearchAssistant).GetAsync($"{Url}?kind=0&status=0");
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Enum_names_work_in_any_case()
    {
        var id = await InsertAsync();   // PENDING
        var response = await api.CreateClientAs(Roles.ResearchAssistant).GetAsync($"{Url}?kind=lab&status=Pending");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ShouldContain(id);
    }

    // ---- CompleteAsync (used by US-14 and the ADR-0003 job) ----------------------------------------

    [Fact]
    public async Task CompleteAsync_moves_APPROVED_to_COMPLETED_and_refuses_PENDING()
    {
        var approved = await InsertAsync(status: ReservationStatus.APPROVED);
        var pending = await InsertAsync();
        var assistantId = Guid.NewGuid();

        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();

        var done = await engine.CompleteAsync(approved, assistantId, Cause.USER, "Training completed");
        done.Status.ShouldBe(ReservationStatus.COMPLETED);

        var ex = await Should.ThrowAsync<Bookademic.SharedKernel.Errors.DomainException>(() =>
            engine.CompleteAsync(pending, assistantId, Cause.AUTO_COMPLETED, null));
        ex.Code.ShouldBe("INVALID_STATE_TRANSITION");
    }

    // ---- requests whose start time has passed (US-08 findings) ------------------------------------

    [Fact]
    public async Task Approving_a_request_whose_start_time_has_passed_is_409()
    {
        var id = await InsertAsync(start: DateTimeOffset.UtcNow.AddHours(-2));

        var response = await api.CreateClientAs(Roles.ResearchAssistant).PostAsync($"{Url}/{id}/approve", null);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task Expiry_closes_started_PENDING_requests_in_PostgreSQL_and_keeps_future_ones()
    {
        var ownerId = Guid.NewGuid();
        var started = await InsertAsync(ownerId, start: DateTimeOffset.UtcNow.AddHours(-1));
        var future = await InsertAsync(ownerId);

        await using (var scope = api.CreateScope())
        {
            // The job is disabled in the tests (ApiFactory); call the same method it runs.
            var engine = scope.ServiceProvider.GetRequiredService<Bookademic.Booking.Core.Engine.BookingEngine>();
            (await engine.ExpireStartedRequestsAsync()).ShouldBeGreaterThanOrEqualTo(1);
        }

        var history = await JsonOf(await api.CreateClientAs(Roles.Student, ownerId).GetAsync($"{Url}/{started}/history"));
        var last = history.EnumerateArray().Last();
        last.GetProperty("to").GetString().ShouldBe("CANCELLED");
        last.GetProperty("changedBy").GetGuid().ShouldBe(ownerId);
        last.GetProperty("reason").GetString().ShouldBe("Expired: not approved before the start time");

        var futureHistory = await JsonOf(await api.CreateClientAs(Roles.Student, ownerId).GetAsync($"{Url}/{future}/history"));
        futureHistory.EnumerateArray().Last().GetProperty("to").GetString().ShouldBe("PENDING");
    }
}
