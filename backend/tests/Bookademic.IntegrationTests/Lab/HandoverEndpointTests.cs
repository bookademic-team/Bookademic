using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Booking.Core.Services;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-15 (#19), FR-M3-09, FR-M3-10: handover code, check-in and return against a real PostgreSQL, and the ADR-0008
/// no-show rule. Every acceptance criterion of the backlog has at least one test here (DoD).
/// Reservations are inserted directly with their history rows; every test uses its own resource and users.
/// </summary>
[Collection(ApiCollection.Name)]
public class HandoverEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/reservations";
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    private readonly Guid _assistantId = Guid.NewGuid();

    private HttpClient Assistant() => api.CreateClientAs(Roles.ResearchAssistant, _assistantId);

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

    private async Task<Guid> InsertAsync(ReservationStatus status = ReservationStatus.APPROVED,
        ReservationKind kind = ReservationKind.LAB, DateTimeOffset? end = null, Guid? approvedBy = null,
        Guid? resourceId = null)
    {
        var owner = Guid.NewGuid();
        var to = end ?? Tomorrow10.AddHours(1);
        var reservation = new Reservation(Guid.NewGuid(), kind, resourceId ?? Guid.NewGuid(), owner, to.AddHours(-1), to, "US-15 test", status);

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, ReservationStatus.PENDING, owner, null));
        if (approvedBy is { } approver)
            db.StatusChanges.Add(new StatusChange(reservation.Id, ReservationStatus.PENDING, ReservationStatus.APPROVED, approver, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<string> IssueAsync(Guid id)
    {
        var response = await Assistant().PostAsync($"{Url}/{id}/handover-code", null);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await JsonOf(response)).GetProperty("code").GetString()!;
    }

    private Task<HttpResponseMessage> CheckInAsync(Guid id, string? code) =>
        Assistant().PostAsJsonAsync($"{Url}/{id}/check-in", new { code });

    private Task<HttpResponseMessage> ReturnAsync(Guid id) => Assistant().PostAsync($"{Url}/{id}/return", null);

    private static string WrongFor(string code) => code == "000000" ? "000001" : "000000";

    private async Task<ReservationStatus> StatusOfAsync(Guid id)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        return await db.Reservations.Where(r => r.Id == id).Select(r => r.Status).SingleAsync();
    }

    // ---- code --------------------------------------------------------------------------------------

    [Fact]
    public async Task Code_for_an_APPROVED_reservation_has_6_digits_and_expires_after_15_minutes()
    {
        var id = await InsertAsync();
        var before = DateTimeOffset.UtcNow;

        var response = await Assistant().PostAsync($"{Url}/{id}/handover-code", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        var code = body.GetProperty("code").GetString()!;
        code.ShouldMatch("^[0-9]{6}$");
        body.GetProperty("expiresAt").GetDateTimeOffset()
            .ShouldBeInRange(before.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));

        await using var scope = api.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<LabDbContext>().HandoverCodes.SingleAsync(h => h.ReservationId == id);
        stored.CodeHash.ShouldNotContain(code);
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.CHECKED_IN)]
    [InlineData(ReservationStatus.COMPLETED)]
    [InlineData(ReservationStatus.NO_SHOW)]
    public async Task Any_other_status_gets_no_code_and_no_check_in_409(ReservationStatus status)
    {
        var id = await InsertAsync(status);

        await ShouldBeProblem(await Assistant().PostAsync($"{Url}/{id}/handover-code", null), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        await ShouldBeProblem(await CheckInAsync(id, "123456"), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task An_appointment_has_no_handover_409()
    {
        var id = await InsertAsync(kind: ReservationKind.APPOINTMENT);

        await ShouldBeProblem(await Assistant().PostAsync($"{Url}/{id}/handover-code", null), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        await ShouldBeProblem(await CheckInAsync(id, "123456"), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        await ShouldBeProblem(await ReturnAsync(id), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task A_device_in_maintenance_gets_no_code_409_until_the_maintenance_ends()
    {
        var resource = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204 Electronics Lab", null);
        await using (var scope = api.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
            db.Resources.Add(resource);
            await db.SaveChangesAsync();
        }
        // It has already started, so the maintenance does not cancel it.
        var id = await InsertAsync(end: DateTimeOffset.UtcNow.AddMinutes(30), resourceId: resource.Id);
        var maintenanceUrl = $"/api/v1/resources/{resource.Id}/maintenance";
        (await Assistant().PostAsJsonAsync(maintenanceUrl, new { reason = "Calibration of the probe" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldBeProblem(await Assistant().PostAsync($"{Url}/{id}/handover-code", null), HttpStatusCode.Conflict, "RESOURCE_IN_MAINTENANCE");

        (await Assistant().DeleteAsync(maintenanceUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await IssueAsync(id)).ShouldMatch("^[0-9]{6}$");
    }

    // ---- check-in and return -----------------------------------------------------------------------

    [Fact]
    public async Task Correct_code_checks_the_device_out_and_the_return_completes_the_reservation()
    {
        var id = await InsertAsync();
        var code = await IssueAsync(id);

        var checkIn = await CheckInAsync(id, code);
        checkIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(checkIn);
        body.GetProperty("id").GetGuid().ShouldBe(id);
        body.GetProperty("kind").GetString().ShouldBe("LAB");
        body.GetProperty("status").GetString().ShouldBe("CHECKED_IN");

        var returned = await ReturnAsync(id);
        returned.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(returned)).GetProperty("status").GetString().ShouldBe("COMPLETED");

        var history = (await JsonOf(await Assistant().GetAsync($"{Url}/{id}/history"))).EnumerateArray().ToArray();
        history.Select(h => h.GetProperty("to").GetString()).ShouldBe(["PENDING", "CHECKED_IN", "COMPLETED"]);
        history.Skip(1).ShouldAllBe(h => h.GetProperty("changedBy").GetGuid() == _assistantId);
    }

    [Fact]
    public async Task Wrong_code_is_400_and_the_reservation_stays_APPROVED()
    {
        var id = await InsertAsync();
        var code = await IssueAsync(id);

        await ShouldBeProblem(await CheckInAsync(id, WrongFor(code)), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");

        (await StatusOfAsync(id)).ShouldBe(ReservationStatus.APPROVED);
        (await CheckInAsync(id, code)).StatusCode.ShouldBe(HttpStatusCode.OK);   // one typo does not block the handover
    }

    [Fact]
    public async Task Reused_code_is_400()
    {
        var id = await InsertAsync();
        var code = await IssueAsync(id);
        (await CheckInAsync(id, code)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldBeProblem(await CheckInAsync(id, code), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");
    }

    [Fact]
    public async Task Expired_code_is_400_and_a_new_code_works()
    {
        var id = await InsertAsync();
        var expired = await IssueAsync(id);
        await using (var scope = api.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LabDbContext>().Database.ExecuteSqlAsync(
                $"UPDATE lab.handover_codes SET expires_at = now() - interval '1 second' WHERE reservation_id = {id}");

        await ShouldBeProblem(await CheckInAsync(id, expired), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");

        (await CheckInAsync(id, await IssueAsync(id))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_an_issued_code_check_in_is_400()
    {
        var id = await InsertAsync();
        await ShouldBeProblem(await CheckInAsync(id, "123456"), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");
    }

    [Fact]
    public async Task After_5_wrong_attempts_even_at_the_same_time_the_correct_code_is_refused()
    {
        var id = await InsertAsync();
        var code = await IssueAsync(id);

        var wrong = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CheckInAsync(id, WrongFor(code))));
        wrong.ShouldAllBe(r => r.StatusCode == HttpStatusCode.BadRequest);

        await ShouldBeProblem(await CheckInAsync(id, code), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");
        (await StatusOfAsync(id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task Two_check_ins_with_the_same_code_at_the_same_time_only_one_wins()
    {
        var id = await InsertAsync();
        var code = await IssueAsync(id);

        var responses = await Task.WhenAll(CheckInAsync(id, code), CheckInAsync(id, code));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        await ShouldBeProblem(responses.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.BadRequest, "INVALID_HANDOVER_CODE");
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData(null)]
    public async Task Code_that_is_not_6_digits_is_400_VALIDATION_ERROR(string? code)
    {
        var id = await InsertAsync();
        await ShouldBeProblem(await CheckInAsync(id, code), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task Only_a_CHECKED_IN_reservation_can_be_returned_409(ReservationStatus status)
    {
        var id = await InsertAsync(status);
        await ShouldBeProblem(await ReturnAsync(id), HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    // ---- access ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Only_a_research_assistant_handles_the_handover_403(string role)
    {
        var id = await InsertAsync();
        var client = api.CreateClientAs(role);

        await ShouldBeProblem(await client.PostAsync($"{Url}/{id}/handover-code", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ShouldBeProblem(await client.PostAsJsonAsync($"{Url}/{id}/check-in", new { code = "123456" }), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ShouldBeProblem(await client.PostAsync($"{Url}/{id}/return", null), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401() =>
        (await api.CreateClient().PostAsync($"{Url}/{Guid.NewGuid()}/handover-code", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Unknown_reservation_is_404()
    {
        var id = Guid.NewGuid();
        await ShouldBeProblem(await Assistant().PostAsync($"{Url}/{id}/handover-code", null), HttpStatusCode.NotFound, "NOT_FOUND");
        await ShouldBeProblem(await CheckInAsync(id, "123456"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ShouldBeProblem(await ReturnAsync(id), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---- no-show (ADR-0008) ------------------------------------------------------------------------

    [Fact]
    public async Task Only_APPROVED_lab_reservations_that_ended_more_than_15_minutes_ago_become_NO_SHOW()
    {
        var now = DateTimeOffset.UtcNow;
        var missed = await InsertAsync(end: now.AddMinutes(-16), approvedBy: _assistantId);
        var inGrace = await InsertAsync(end: now.AddMinutes(-13), approvedBy: _assistantId);
        var handedOver = await InsertAsync(ReservationStatus.CHECKED_IN, end: now.AddHours(-2));
        var appointment = await InsertAsync(kind: ReservationKind.APPOINTMENT, end: now.AddHours(-2));

        await using (var scope = api.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<NoShowService>().CloseMissedAsync()).ShouldBeGreaterThanOrEqualTo(1);

        (await StatusOfAsync(missed)).ShouldBe(ReservationStatus.NO_SHOW);
        (await StatusOfAsync(inGrace)).ShouldBe(ReservationStatus.APPROVED);
        (await StatusOfAsync(handedOver)).ShouldBe(ReservationStatus.CHECKED_IN);
        (await StatusOfAsync(appointment)).ShouldBe(ReservationStatus.APPROVED);

        var last = (await JsonOf(await Assistant().GetAsync($"{Url}/{missed}/history"))).EnumerateArray().Last();
        last.GetProperty("changedBy").GetGuid().ShouldBe(_assistantId);   // who approved the request
    }
}
