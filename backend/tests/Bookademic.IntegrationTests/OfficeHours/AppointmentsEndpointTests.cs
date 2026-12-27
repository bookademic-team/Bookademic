using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.OfficeHours;

// US-18 (#22): POST /appointments and GET /appointments/my against a real PostgreSQL.
// Test cases: docs/architecture/sequence/US-18.md §4 and docs/test-plan.md §2, §3.1, §3.2.
[Collection(ApiCollection.Name)]
public class AppointmentsEndpointTests(ApiFactory api)
{
    private static WebApplicationFactory<Program>? _app;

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

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Creates a weekly hour for a new (or given) host and returns its future slots, earliest first.</summary>
    private async Task<JsonElement[]> SlotsOfNewScheduleAsync(Guid? hostId = null, string day = "MONDAY",
        string start = "10:00", string end = "12:00", int slotMinutes = 30)
    {
        var host = ClientAs(Roles.Instructor, hostId ?? Guid.NewGuid());
        var created = await host.PostAsJsonAsync("/api/v1/office-hours",
            new { type = "OFFICE_HOUR", dayOfWeek = day, startTime = start, endTime = end, slotMinutes, location = "A-101" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // From tomorrow 00:00 Istanbul: today may be partly over (on a Monday at 11:10 only 11:30 is left),
        // so the first slots would not all be on the same day.
        var istanbulNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
        var from = new DateTimeOffset(istanbulNow.Date.AddDays(1), TimeSpan.FromHours(3));
        return (await host.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Q(from)}&to={Q(from.AddDays(21))}"))!;
    }

    private static Guid IdOf(JsonElement e) => e.GetProperty("id").GetGuid();

    private static object Body(Guid slotId, string topic = "I would like to discuss my project measurements.") =>
        new { slotId, topic };

    [Fact]
    public async Task Student_books_a_free_slot_and_sees_it_in_my_appointments()
    {
        var hostId = Guid.NewGuid();
        var slot = (await SlotsOfNewScheduleAsync(hostId))[0];
        var studentId = Guid.NewGuid();
        var student = ClientAs(Roles.Student, studentId);

        var response = await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slot), "  I need an oscilloscope for my project.  "));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        created.GetProperty("status").GetString().ShouldBe("APPROVED");
        created.GetProperty("slotId").GetGuid().ShouldBe(IdOf(slot));
        created.GetProperty("hostId").GetGuid().ShouldBe(hostId);
        created.GetProperty("studentId").GetGuid().ShouldBe(studentId);
        created.GetProperty("scheduleType").GetString().ShouldBe("OFFICE_HOUR");
        created.GetProperty("topic").GetString().ShouldBe("I need an oscilloscope for my project.");
        created.GetProperty("location").GetString().ShouldBe("A-101");
        created.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(slot.GetProperty("startsAt").GetDateTimeOffset());
        var appointmentId = IdOf(created);

        // One M2 reservation of kind APPOINTMENT with the same id, and one history row.
        await using (var scope = App.Services.CreateAsyncScope())
        {
            var booking = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            var reservation = await booking.Reservations.SingleAsync(r => r.Id == appointmentId);
            reservation.Kind.ShouldBe(ReservationKind.APPOINTMENT);
            reservation.ResourceId.ShouldBe(IdOf(slot));
            reservation.OwnerId.ShouldBe(studentId);
            (await booking.StatusChanges.CountAsync(c => c.ReservationId == appointmentId)).ShouldBe(1);

            var lookup = scope.ServiceProvider.GetRequiredService<IAppointmentLookup>();
            var info = await lookup.FindAsync(appointmentId);
            info.ShouldNotBeNull();
            info.HostId.ShouldBe(hostId);
            info.StudentId.ShouldBe(studentId);
            info.Type.ShouldBe(ScheduleType.OFFICE_HOUR);
        }

        var mine = await student.GetFromJsonAsync<JsonElement[]>("/api/v1/appointments/my");
        mine!.Single().GetProperty("id").GetGuid().ShouldBe(appointmentId);

        // The slot is no longer offered as available.
        var now = DateTimeOffset.UtcNow;
        var free = await student.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{slot.GetProperty("scheduleId").GetGuid()}/slots?from={Q(now)}&to={Q(now.AddDays(21))}");
        free!.ShouldNotContain(s => IdOf(s) == IdOf(slot));
    }

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Only_a_student_can_book_403(string role)
    {
        var slot = (await SlotsOfNewScheduleAsync())[0];
        var response = await ClientAs(role).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slot)));
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(response)).ShouldBe("FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await App.CreateClient().PostAsJsonAsync("/api/v1/appointments", Body(Guid.NewGuid()));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public async Task Topic_must_be_10_to_500_characters(int length, bool accepted)
    {
        var slot = (await SlotsOfNewScheduleAsync())[0];
        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments",
            Body(IdOf(slot), new string('a', length)));

        response.StatusCode.ShouldBe(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest);
        if (!accepted) (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("              ")]
    public async Task Missing_or_blank_topic_is_400(string? topic)
    {
        var slot = (await SlotsOfNewScheduleAsync())[0];
        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", new { slotId = IdOf(slot), topic });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Missing_slotId_is_400()
    {
        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments",
            new { topic = "A topic that is long enough." });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task Unknown_slot_is_404()
    {
        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(Guid.NewGuid()));
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOf(response)).ShouldBe("NOT_FOUND");
    }

    [Fact]
    public async Task Slot_that_is_already_taken_is_409_SLOT_UNAVAILABLE()
    {
        var slot = (await SlotsOfNewScheduleAsync())[0];
        (await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slot))))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var second = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slot)));
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(second)).ShouldBe("SLOT_UNAVAILABLE");
    }

    [Fact]
    public async Task Parallel_bookings_of_one_slot_give_exactly_one_201()
    {
        var slot = (await SlotsOfNewScheduleAsync())[0];
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slot)))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(9);
        foreach (var r in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            (await CodeOf(r)).ShouldBe("SLOT_UNAVAILABLE");
    }

    [Fact]
    public async Task Slot_whose_start_has_passed_is_400_INVALID_INTERVAL()
    {
        var slots = await SlotsOfNewScheduleAsync();
        var scheduleId = slots[0].GetProperty("scheduleId").GetGuid();
        var hostId = slots[0].GetProperty("hostId").GetGuid();
        var past = new Slot(Guid.NewGuid(), scheduleId, hostId, ScheduleType.OFFICE_HOUR,
            DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(29));
        await using (var scope = App.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfficeHoursDbContext>();
            db.Slots.Add(past);
            await db.SaveChangesAsync();
        }

        var response = await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(past.Id));
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("INVALID_INTERVAL");
    }

    [Fact]
    public async Task Second_appointment_with_the_same_host_on_the_same_day_is_409_DAILY_APPOINTMENT_LIMIT()
    {
        var slots = await SlotsOfNewScheduleAsync(); // 10:00, 10:30, 11:00, 11:30 on the same Monday
        var studentId = Guid.NewGuid();
        var student = ClientAs(Roles.Student, studentId);

        var first = await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[0])));
        first.StatusCode.ShouldBe(HttpStatusCode.Created);

        var second = await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[1])));
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(second)).ShouldBe("DAILY_APPOINTMENT_LIMIT");

        // Another student may still book the same host that day.
        (await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[1]))))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // After the first one is cancelled, the student may book again (only APPROVED counts).
        var firstId = IdOf(await first.Content.ReadFromJsonAsync<JsonElement>());
        await using (var scope = App.Services.CreateAsyncScope())
        {
            var booking = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            await booking.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE booking.reservations SET status = 'CANCELLED' WHERE id = {firstId}");
        }
        (await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[2]))))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var cancelled = await student.GetFromJsonAsync<JsonElement[]>("/api/v1/appointments/my?status=CANCELLED");
        cancelled!.Single().GetProperty("id").GetGuid().ShouldBe(firstId);
    }

    [Fact]
    public async Task Parallel_bookings_of_different_slots_of_one_host_on_one_day_give_exactly_one_201()
    {
        // Review #111: the EXCLUDE constraint protects only the same slot; the daily limit needs the advisory lock.
        var slots = await SlotsOfNewScheduleAsync(day: "SATURDAY", start: "09:00", end: "12:00", slotMinutes: 20);
        var sameDay = slots.Take(8).ToArray(); // 09:00 … 11:20 on the same Saturday
        var student = ClientAs(Roles.Student);

        var responses = await Task.WhenAll(sameDay.Select(s =>
            student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(s)))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(sameDay.Length - 1);
        foreach (var r in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            (await CodeOf(r)).ShouldBe("DAILY_APPOINTMENT_LIMIT");
    }

    [Fact]
    public async Task Same_day_with_another_host_is_allowed()
    {
        var a = (await SlotsOfNewScheduleAsync(day: "TUESDAY"))[0];
        var b = (await SlotsOfNewScheduleAsync(day: "TUESDAY", start: "13:00", end: "14:00"))[0];
        var student = ClientAs(Roles.Student);

        (await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(a)))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(b)))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Late_evening_and_after_midnight_are_different_Istanbul_days()
    {
        var hostId = Guid.NewGuid();
        var evening = (await SlotsOfNewScheduleAsync(hostId, "WEDNESDAY", "23:00", "23:59", 20))
            .First(s => s.GetProperty("startsAt").GetDateTimeOffset().ToOffset(TimeSpan.FromHours(3)).Hour == 23
                        && s.GetProperty("startsAt").GetDateTimeOffset().ToOffset(TimeSpan.FromHours(3)).Minute == 20);
        var nextDay = (await SlotsOfNewScheduleAsync(hostId, "THURSDAY", "00:00", "01:00", 20))
            .First(s => s.GetProperty("startsAt").GetDateTimeOffset() == evening.GetProperty("startsAt").GetDateTimeOffset().AddMinutes(40));
        var student = ClientAs(Roles.Student);

        (await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(evening)))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await student.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(nextDay)))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task My_appointments_only_shows_the_callers_own_and_filters_by_range()
    {
        var slots = await SlotsOfNewScheduleAsync(day: "FRIDAY");
        var me = ClientAs(Roles.Student);
        (await me.PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[0])))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ClientAs(Roles.Student).PostAsJsonAsync("/api/v1/appointments", Body(IdOf(slots[1]))))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        (await me.GetFromJsonAsync<JsonElement[]>("/api/v1/appointments/my"))!.Length.ShouldBe(1);

        var start = slots[0].GetProperty("startsAt").GetDateTimeOffset();
        (await me.GetFromJsonAsync<JsonElement[]>($"/api/v1/appointments/my?from={Q(start.AddMinutes(1))}"))!.ShouldBeEmpty();

        var reversed = await me.GetAsync($"/api/v1/appointments/my?from={Q(start)}&to={Q(start.AddDays(-1))}");
        reversed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(reversed)).ShouldBe("INVALID_INTERVAL");

        (await ClientAs(Roles.Instructor).GetAsync("/api/v1/appointments/my")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
