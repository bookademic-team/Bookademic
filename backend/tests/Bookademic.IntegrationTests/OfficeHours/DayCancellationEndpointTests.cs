using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Bookademic.IntegrationTests.OfficeHours;

// US-20 (#24): POST /office-hours/{scheduleId}/cancellations against a real PostgreSQL.
// Acceptance (FR-M4-07, test plan §3.4): SECRETARY/ADMIN or the host, otherwise 403; reason 5–500 characters;
// a date before today → 400; every APPROVED appointment of the day that has not started yet becomes CANCELLED;
// the affected students are notified (OfficeHourDayCancelled → M1, US-04); the counts are returned.
[Collection(ApiCollection.Name)]
public class DayCancellationEndpointTests(ApiFactory api)
{
    private static WebApplicationFactory<Program>? _app;
    private static readonly TimeSpan IstanbulOffset = TimeSpan.FromHours(3);

    /// <summary>Every OfficeHourDayCancelled the API published, by schedule id.</summary>
    private static readonly ConcurrentDictionary<Guid, ConcurrentBag<OfficeHourDayCancelled>> Published = new();

    // Until US-06 (CreateAsync) and US-09 (CancelAsync) are in BookingEngine, the API runs with stand-ins.
    private static void UseStandIns(IServiceCollection s)
    {
        s.AddScoped<BookingEngine>();
        s.AddScoped<StandInBookingEngine>();
        s.AddScoped<IBookingEngine, DayCancelStandInBookingEngine>();
        s.AddScoped<IEventHandler<OfficeHourDayCancelled>, CapturingHandler>();
    }

    private WebApplicationFactory<Program> App => _app ??= api.WithWebHostBuilder(b => b.ConfigureTestServices(UseStandIns));

    /// <summary>The same API, but its clock says <paramref name="now"/> (for "today" and "already started").</summary>
    private WebApplicationFactory<Program> AppAt(DateTimeOffset now) => api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
    {
        UseStandIns(s);
        s.AddSingleton<TimeProvider>(new FixedClock(now));
    }));

    private static HttpClient ClientAs(WebApplicationFactory<Program> app, string role, Guid? userId = null)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", LongToken(userId ?? Guid.NewGuid(), role));
        return client;
    }

    /// <summary>Like ApiFactory.CreateToken, but valid for 30 days, so it is still valid when AppAt moves the clock ahead.</summary>
    private static string LongToken(Guid userId, string role) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "bookademic-api",
            Audience = "bookademic-web",
            NotBefore = DateTime.UtcNow.AddMinutes(-5),
            Expires = DateTime.UtcNow.AddDays(30),
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["role"] = role, ["name"] = "Test User" },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey)), SecurityAlgorithms.HmacSha256)
        });

    private HttpClient ClientAs(string role, Guid? userId = null) => ClientAs(App, role, userId);

    private static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));
    private static Guid IdOf(JsonElement e) => e.GetProperty("id").GetGuid();
    private static DateTimeOffset StartOf(JsonElement e) => e.GetProperty("startsAt").GetDateTimeOffset();
    private static string IstanbulDate(JsonElement slot) => StartOf(slot).ToOffset(IstanbulOffset).ToString("yyyy-MM-dd");

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Creates a weekly hour (10:00–12:00, 4 slots of 30 min) and returns the schedule id and its slots
    /// of the first full future day, earliest first.</summary>
    private async Task<(Guid ScheduleId, JsonElement[] Day)> ScheduleAsync(Guid hostId, string day)
    {
        var host = ClientAs(Roles.Instructor, hostId);
        var created = await host.PostAsJsonAsync("/api/v1/office-hours", new
        {
            type = "OFFICE_HOUR", dayOfWeek = day, startTime = "10:00", endTime = "12:00", slotMinutes = 30, location = "B-204"
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = IdOf(await created.Content.ReadFromJsonAsync<JsonElement>());

        var now = DateTimeOffset.UtcNow;
        var all = (await host.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Q(now)}&to={Q(now.AddDays(21))}"))!;
        // Skip today if part of it has already passed, so we always get one full day of 4 slots.
        var fullDay = all.GroupBy(IstanbulDate).First(g => g.Count() == 4).Key;
        return (id, all.Where(s => IstanbulDate(s) == fullDay).ToArray());
    }

    private async Task<(Guid Appointment, Guid Student)> BookAsync(JsonElement slot)
    {
        var studentId = Guid.NewGuid();
        var response = await ClientAs(Roles.Student, studentId).PostAsJsonAsync("/api/v1/appointments",
            new { slotId = IdOf(slot), topic = "Questions about the second lab report." });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (IdOf(await response.Content.ReadFromJsonAsync<JsonElement>()), studentId);
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient client, Guid scheduleId, string? date,
        string? reason = "Instructor attending a conference") =>
        client.PostAsJsonAsync($"/api/v1/office-hours/{scheduleId}/cancellations", new { date, reason });

    private async Task<string> StatusOf(Guid reservationId)
    {
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        return await db.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM booking.reservations WHERE id = {reservationId}")
            .SingleAsync();
    }

    private async Task SetStatus(Guid reservationId, string status)
    {
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE booking.reservations SET status = {status} WHERE id = {reservationId}");
    }

    // ---- Main flow ----------------------------------------------------------------------------------

    [Fact]
    public async Task Host_cancels_a_day_with_3_appointments_of_3_students()
    {
        var hostId = Guid.NewGuid();
        var (scheduleId, day) = await ScheduleAsync(hostId, "MONDAY");
        var date = IstanbulDate(day[0]);
        var booked = new[] { await BookAsync(day[0]), await BookAsync(day[1]), await BookAsync(day[2]) };

        var response = await CancelAsync(ClientAs(Roles.Instructor, hostId), scheduleId, date);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        result.GetProperty("scheduleId").GetGuid().ShouldBe(scheduleId);
        result.GetProperty("date").GetString().ShouldBe(date);
        result.GetProperty("cancelledAppointments").GetInt32().ShouldBe(3);
        result.GetProperty("notifiedStudents").GetInt32().ShouldBe(3);

        foreach (var (appointment, _) in booked)
            (await StatusOf(appointment)).ShouldBe("CANCELLED");

        // The event for M1 (US-04) was delivered before the 200 response (ADR-0003), with every student.
        var e = Published[scheduleId].ShouldHaveSingleItem();
        e.HostId.ShouldBe(hostId);
        e.Date.ToString("yyyy-MM-dd").ShouldBe(date);
        e.Reason.ShouldBe("Instructor attending a conference");
        e.AppointmentIds.ShouldBe(booked.Select(b => b.Appointment), ignoreOrder: true);
        e.StudentIds.ShouldBe(booked.Select(b => b.Student), ignoreOrder: true);

        // The day's slots are no longer offered; the next week is untouched.
        var host = ClientAs(Roles.Instructor, hostId);
        var from = StartOf(day[0]).AddHours(-1);
        (await host.GetFromJsonAsync<JsonElement[]>(
                $"/api/v1/office-hours/{scheduleId}/slots?from={Q(from)}&to={Q(from.AddHours(4))}&onlyAvailable=false"))!
            .ShouldAllBe(s => !s.GetProperty("available").GetBoolean());
        (await host.GetFromJsonAsync<JsonElement[]>(
                $"/api/v1/office-hours/{scheduleId}/slots?from={Q(from.AddDays(7))}&to={Q(from.AddDays(7).AddHours(4))}"))!
            .Length.ShouldBe(4);
    }

    [Fact]
    public async Task Only_APPROVED_appointments_that_have_not_started_are_cancelled_and_counted()
    {
        var hostId = Guid.NewGuid();
        var (scheduleId, day) = await ScheduleAsync(hostId, "TUESDAY");
        var date = IstanbulDate(day[0]);
        var started = await BookAsync(day[0]);
        var completed = await BookAsync(day[1]);
        var approved1 = await BookAsync(day[2]);
        var approved2 = await BookAsync(day[3]);
        await SetStatus(completed.Appointment, "COMPLETED");

        // It is now 10:05 on that day (today is allowed): the 10:00 appointment has already started.
        var app = AppAt(StartOf(day[0]).AddMinutes(5));
        var response = await CancelAsync(ClientAs(app, Roles.Secretary), scheduleId, date);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        result.GetProperty("cancelledAppointments").GetInt32().ShouldBe(2);
        result.GetProperty("notifiedStudents").GetInt32().ShouldBe(2);

        (await StatusOf(started.Appointment)).ShouldBe("APPROVED");
        (await StatusOf(completed.Appointment)).ShouldBe("COMPLETED");
        (await StatusOf(approved1.Appointment)).ShouldBe("CANCELLED");
        (await StatusOf(approved2.Appointment)).ShouldBe("CANCELLED");
        Published[scheduleId].ShouldHaveSingleItem().StudentIds
            .ShouldBe([approved1.Student, approved2.Student], ignoreOrder: true);
    }

    [Fact]
    public async Task Day_without_appointments_and_a_second_cancellation_return_zero()
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "WEDNESDAY");
        var date = IstanbulDate(day[0]);
        var secretary = ClientAs(Roles.Secretary);

        for (var call = 0; call < 2; call++)
        {
            var response = await CancelAsync(secretary, scheduleId, date);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            result.GetProperty("cancelledAppointments").GetInt32().ShouldBe(0);
            result.GetProperty("notifiedStudents").GetInt32().ShouldBe(0);
        }
        Published.ContainsKey(scheduleId).ShouldBeFalse();   // nobody to notify
    }

    [Fact]
    public async Task Cancelling_the_same_day_again_does_not_count_the_same_appointments_twice()
    {
        var hostId = Guid.NewGuid();
        var (scheduleId, day) = await ScheduleAsync(hostId, "THURSDAY");
        var date = IstanbulDate(day[0]);
        await BookAsync(day[0]);

        var first = await CancelAsync(ClientAs(Roles.Admin), scheduleId, date);
        var second = await CancelAsync(ClientAs(Roles.Admin), scheduleId, date);

        (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cancelledAppointments").GetInt32().ShouldBe(1);
        (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cancelledAppointments").GetInt32().ShouldBe(0);
    }

    // ---- Who may cancel -----------------------------------------------------------------------------

    [Theory]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Secretary_and_admin_get_200(string role)
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "FRIDAY");
        (await CancelAsync(ClientAs(role), scheduleId, IstanbulDate(day[0]))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(Roles.Instructor)]          // another instructor, not the host
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Student)]
    public async Task Anyone_else_gets_403_and_nothing_changes(string role)
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "MONDAY");
        var booked = await BookAsync(day[0]);

        var response = await CancelAsync(ClientAs(role), scheduleId, IstanbulDate(day[0]));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(response)).ShouldBe("FORBIDDEN");
        (await StatusOf(booked.Appointment)).ShouldBe("APPROVED");
    }

    [Fact]
    public async Task Unknown_schedule_is_404() =>
        (await CodeOf(await CancelAsync(ClientAs(Roles.Secretary), Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddDays(7).ToString("yyyy-MM-dd")))).ShouldBe("NOT_FOUND");

    [Fact]
    public async Task Without_a_token_it_is_401() =>
        (await CancelAsync(App.CreateClient(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(7).ToString("yyyy-MM-dd")))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    // ---- Validation ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(5)]
    [InlineData(500)]
    public async Task Reason_of_5_and_500_characters_is_200(int length)
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "TUESDAY");
        (await CancelAsync(ClientAs(Roles.Secretary), scheduleId, IstanbulDate(day[0]), new string('r', length)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abcd")]            // 4 characters
    [InlineData("     ")]           // blank
    public async Task Missing_blank_or_short_reason_is_400_VALIDATION_ERROR(string? reason)
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "WEDNESDAY");
        var response = await CancelAsync(ClientAs(Roles.Secretary), scheduleId, IstanbulDate(day[0]), reason);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Reason_of_501_characters_is_400_VALIDATION_ERROR()
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "THURSDAY");
        var response = await CancelAsync(ClientAs(Roles.Secretary), scheduleId, IstanbulDate(day[0]), new string('r', 501));
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-date")]
    public async Task Missing_or_invalid_date_is_400_VALIDATION_ERROR(string? date)
    {
        var (scheduleId, _) = await ScheduleAsync(Guid.NewGuid(), "FRIDAY");
        var response = await CancelAsync(ClientAs(Roles.Secretary), scheduleId, date);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task A_date_before_today_is_400_and_nothing_changes()
    {
        var (scheduleId, day) = await ScheduleAsync(Guid.NewGuid(), "MONDAY");
        var booked = await BookAsync(day[0]);

        // The day after the appointment: its date is now "yesterday".
        var app = AppAt(StartOf(day[0]).AddDays(1));
        var response = await CancelAsync(ClientAs(app, Roles.Secretary), scheduleId, IstanbulDate(day[0]));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
        (await StatusOf(booked.Appointment)).ShouldBe("APPROVED");
    }

    // ---- Test doubles -------------------------------------------------------------------------------

    private sealed class CapturingHandler : IEventHandler<OfficeHourDayCancelled>
    {
        public Task HandleAsync(OfficeHourDayCancelled e, CancellationToken ct)
        {
            Published.GetOrAdd(e.ScheduleId, _ => []).Add(e);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

/// <summary>
/// TEMPORARY test stand-in until US-09 (#13, Sıla) implements BookingEngine.CancelAsync.
/// CancelAsync writes the status change exactly as database.md §2.2 describes (reservation status + one history row),
/// inside the caller's transaction. Everything else goes to <see cref="StandInBookingEngine"/>.
/// When US-06 and US-09 are merged, delete this class and the stand-in registrations in DayCancellationEndpointTests.
/// </summary>
internal sealed class DayCancelStandInBookingEngine(StandInBookingEngine inner, BookingDbContext db) : IBookingEngine
{
    public async Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        var current = await inner.GetAsync(reservationId, ct)
                      ?? throw new InvalidOperationException($"Reservation {reservationId} not found.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE booking.reservations SET status = 'CANCELLED' WHERE id = {reservationId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO booking.status_changes (reservation_id, from_status, to_status, changed_by, reason)
             VALUES ({reservationId}, {current.Status.ToString()}, 'CANCELLED', {changedBy}, {reason})
             """, ct);
        return current with { Status = ReservationStatus.CANCELLED };
    }

    public Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default) =>
        inner.CreateAsync(command, ct);

    public Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        inner.ApproveAsync(reservationId, changedBy, ct);

    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) =>
        inner.RejectAsync(reservationId, changedBy, reason, ct);

    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        inner.CompleteAsync(reservationId, changedBy, cause, reason, ct);

    public Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default) =>
        inner.GetAsync(reservationId, ct);

    public Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default) =>
        inner.HasActiveReservationAsync(resourceId, ct);

    public Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default) =>
        inner.CountApprovedAsync(ownerId, resourceIds, ct);

    public Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds, DateTimeOffset from,
        DateTimeOffset to, CancellationToken ct = default) =>
        inner.FindBusyResourcesAsync(resourceIds, from, to, ct);
}
