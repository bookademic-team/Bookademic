using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.OfficeHours;

// US-19 (#23): GET /appointments/incoming?date= against a real PostgreSQL.
// Acceptance: listed in time order for the selected date; cancelled ones included and flagged by status;
// only appointments in the caller's own hours (FR-M4-06, docs/api/openapi.yaml listIncomingAppointments).
[Collection(ApiCollection.Name)]
public class IncomingAppointmentsEndpointTests(ApiFactory api)
{
    private static WebApplicationFactory<Program>? _app;
    private static readonly TimeSpan IstanbulOffset = TimeSpan.FromHours(3);

    // Until US-06 implements BookingEngine.CreateAsync, the API runs with StandInBookingEngine (see that file).
    private WebApplicationFactory<Program> App => _app ??= api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
    {
        s.AddScoped<BookingEngine>();
        s.AddScoped<IBookingEngine, StandInBookingEngine>();
    }));

    private HttpClient ClientAs(string role, Guid? userId = null)
    {
        var client = App.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(userId ?? Guid.NewGuid(), role));
        return client;
    }

    private static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));
    private static Guid IdOf(JsonElement e) => e.GetProperty("id").GetGuid();
    private static DateTimeOffset StartOf(JsonElement e) => e.GetProperty("startsAt").GetDateTimeOffset();
    private static string IstanbulDate(JsonElement slot) => StartOf(slot).ToOffset(IstanbulOffset).ToString("yyyy-MM-dd");

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Creates a weekly hour for the host and returns its slots of the next weeks, earliest first, starting with a full day.</summary>
    private async Task<JsonElement[]> SlotsAsync(Guid hostId, string role = Roles.Instructor, string type = "OFFICE_HOUR",
        string day = "MONDAY", string start = "10:00", string end = "12:00")
    {
        var host = ClientAs(role, hostId);
        var created = await host.PostAsJsonAsync("/api/v1/office-hours", new
        {
            type,
            dayOfWeek = day,
            startTime = start,
            endTime = end,
            slotMinutes = 30,
            location = "B-204",
            deviceCategory = type == "TRAINING" ? "Oscilloscope" : null
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = IdOf(await created.Content.ReadFromJsonAsync<JsonElement>());

        var now = DateTimeOffset.UtcNow;
        var all = (await host.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Q(now)}&to={Q(now.AddDays(21))}"))!;
        // Skip today if part of it has already passed, so the first slots are always one full day.
        // The last day of the window can be partial too (when the test runs during the hour), so use the largest day.
        var perDay = all.GroupBy(IstanbulDate).Max(g => g.Count());
        var fullDay = all.GroupBy(IstanbulDate).First(g => g.Count() == perDay).Key;
        return all.SkipWhile(s => IstanbulDate(s) != fullDay).ToArray();
    }

    private async Task<Guid> BookAsync(JsonElement slot, string topic = "Questions about the second lab report.")
    {
        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", new { slotId = IdOf(slot), topic });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return IdOf(await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    [Fact]
    public async Task Host_sees_the_days_appointments_in_time_order_with_topics()
    {
        var hostId = Guid.NewGuid();
        var slots = await SlotsAsync(hostId);
        var date = IstanbulDate(slots[0]);

        // Booked out of order on purpose: 11:00 first, then 10:00.
        var late = await BookAsync(slots[2], "Late topic: help with the final project.");
        var early = await BookAsync(slots[0], "Early topic: questions about midterm grading.");

        var list = await ClientAs(Roles.Instructor, hostId).GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/incoming?date={date}") ?? [];

        list!.Select(IdOf).ShouldBe([early, late]);
        list[0].GetProperty("topic").GetString().ShouldBe("Early topic: questions about midterm grading.");
        list[0].GetProperty("status").GetString().ShouldBe("APPROVED");
        list[0].GetProperty("hostId").GetGuid().ShouldBe(hostId);
        list[0].GetProperty("location").GetString().ShouldBe("B-204");
        list[0].GetProperty("scheduleType").GetString().ShouldBe("OFFICE_HOUR");
        StartOf(list[0]).ShouldBe(StartOf(slots[0]));
    }

    [Fact]
    public async Task Only_the_callers_own_hours_and_only_the_chosen_date()
    {
        var hostId = Guid.NewGuid();
        var mine = await SlotsAsync(hostId, day: "TUESDAY");
        var someoneElses = await SlotsAsync(Guid.NewGuid(), day: "TUESDAY");
        var date = IstanbulDate(mine[0]);

        var myAppointment = await BookAsync(mine[0]);
        await BookAsync(someoneElses[0]);
        var nextWeek = mine.First(s => IstanbulDate(s) != date);
        await BookAsync(nextWeek);

        var list = await ClientAs(Roles.Instructor, hostId).GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/incoming?date={date}");
        list!.Select(IdOf).ShouldBe([myAppointment]);

        // A day without appointments is an empty list, not an error.
        var empty = DateOnly.Parse(date).AddDays(1).ToString("yyyy-MM-dd");
        (await ClientAs(Roles.Instructor, hostId).GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/incoming?date={empty}"))!
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancelled_appointments_are_included_and_flagged_by_status()
    {
        var hostId = Guid.NewGuid();
        var slots = await SlotsAsync(hostId, day: "WEDNESDAY");
        var date = IstanbulDate(slots[0]);
        var cancelled = await BookAsync(slots[0]);
        var dayCancelled = await BookAsync(slots[1]);
        var active = await BookAsync(slots[2]);

        await using (var scope = App.Services.CreateAsyncScope())
        {
            // A student cancellation (US-09) changes the M2 status ...
            var booking = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            await booking.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE booking.reservations SET status = 'CANCELLED' WHERE id = {cancelled}");
            // ... and a day cancellation (US-20) marks the slot.
            var db = scope.ServiceProvider.GetRequiredService<OfficeHoursDbContext>();
            var slotId = IdOf(slots[1]);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE office_hours.slots SET cancelled_at = now(), cancel_reason = 'Faculty meeting' WHERE id = {slotId}");
        }

        var list = await ClientAs(Roles.Instructor, hostId).GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/incoming?date={date}") ?? [];

        list!.Select(IdOf).ShouldBe([cancelled, dayCancelled, active]);
        list.Select(a => a.GetProperty("status").GetString()).ShouldBe(["CANCELLED", "CANCELLED", "APPROVED"]);
    }

    [Fact]
    public async Task Research_assistant_sees_appointments_of_their_support_and_training_hours()
    {
        var assistantId = Guid.NewGuid();
        var support = await SlotsAsync(assistantId, Roles.ResearchAssistant, "SUPPORT", "THURSDAY", "09:00", "10:00");
        var training = await SlotsAsync(assistantId, Roles.ResearchAssistant, "TRAINING", "THURSDAY", "14:00", "15:00");
        var date = IstanbulDate(support[0]);
        var first = await BookAsync(support[0]);
        var second = await BookAsync(training.First(s => IstanbulDate(s) == date));

        var list = await ClientAs(Roles.ResearchAssistant, assistantId)
            .GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/incoming?date={date}") ?? [];

        list!.Select(IdOf).ShouldBe([first, second]);
        list.Select(a => a.GetProperty("scheduleType").GetString()).ShouldBe(["SUPPORT", "TRAINING"]);
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Other_roles_get_403(string role)
    {
        var response = await ClientAs(role).GetAsync("/api/v1/appointments/incoming?date=2026-12-14");
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(response)).ShouldBe("FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401() =>
        (await App.CreateClient().GetAsync("/api/v1/appointments/incoming?date=2026-12-14"))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    [Theory]
    [InlineData("")]
    [InlineData("?date=")]
    [InlineData("?date=not-a-date")]
    [InlineData("?date=2026-13-40")]
    public async Task Missing_or_invalid_date_is_400_VALIDATION_ERROR(string query)
    {
        var response = await ClientAs(Roles.Instructor).GetAsync($"/api/v1/appointments/incoming{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }
}
