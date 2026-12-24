using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.OfficeHours;

/// <summary>
/// US-21 (#25, FR-M4-08, UC-5): POST /appointments/{appointmentId}/redirect against a real PostgreSQL and the real
/// booking engine. Acceptance: only the instructor's own appointments (else 403); no free slot in the target support
/// hours → 409 NO_AVAILABLE_SLOT; the old appointment becomes CANCELLED and a new one is created; the student is notified.
/// </summary>
[Collection(ApiCollection.Name)]
public class RedirectEndpointTests(ApiFactory api)
{
    private const string Topic = "Questions about the second lab report.";

    private static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));
    private static Guid IdOf(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Url(Guid appointmentId) => $"/api/v1/appointments/{appointmentId}/redirect";

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Weekly hours of a host; returns their slots from the day after tomorrow on (never today, so the time of day does not matter).</summary>
    private async Task<JsonElement[]> SlotsAsync(Guid hostId, string role, string type, string location)
    {
        var host = api.CreateClientAs(role, hostId);
        var created = await host.PostAsJsonAsync("/api/v1/office-hours", new
        {
            type,
            dayOfWeek = "WEDNESDAY",
            startTime = "10:00",
            endTime = "11:00",
            slotMinutes = 20,
            location
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var from = DateTimeOffset.UtcNow.AddDays(2);
        return (await host.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{IdOf(await created.Content.ReadFromJsonAsync<JsonElement>())}/slots?from={Q(from)}&to={Q(from.AddDays(14))}"))!;
    }

    private Task<JsonElement[]> OfficeSlotsAsync(Guid instructorId) => SlotsAsync(instructorId, Roles.Instructor, "OFFICE_HOUR", "A-312");
    private Task<JsonElement[]> SupportSlotsAsync(Guid assistantId) => SlotsAsync(assistantId, Roles.ResearchAssistant, "SUPPORT", "B-101");

    /// <summary>A student with an account row, so the notification can be stored (FK → identity.users).</summary>
    private async Task<Guid> NewStudentAsync()
    {
        var user = User.RegisterStudent($"redirect-{Guid.NewGuid():N}@ankarabilim.edu.tr", "Redirect Student", DateTimeOffset.UtcNow);
        user.SetPasswordHash("not-used-in-these-tests");
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Guid> BookAsync(Guid studentId, JsonElement slot)
    {
        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync("/api/v1/appointments", new { slotId = IdOf(slot), topic = Topic });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return IdOf(await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private async Task<string> StatusOfAsync(Guid reservationId)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        return (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservationId)).Status.ToString();
    }

    /// <summary>An instructor, a student with an appointment in the instructor's office hours, and an assistant's free support slots.</summary>
    private async Task<(Guid Instructor, Guid Student, Guid Appointment, Guid Assistant, JsonElement[] Support)> ArrangeAsync()
    {
        var instructor = Guid.NewGuid();
        var assistant = Guid.NewGuid();
        var student = await NewStudentAsync();
        var appointment = await BookAsync(student, (await OfficeSlotsAsync(instructor))[0]);
        return (instructor, student, appointment, assistant, await SupportSlotsAsync(assistant));
    }

    [Fact]
    public async Task Instructor_redirects_to_a_free_support_slot_old_is_cancelled_new_has_the_same_topic_and_student_is_notified()
    {
        var (instructor, student, appointment, assistant, support) = await ArrangeAsync();

        var response = await api.CreateClientAs(Roles.Instructor, instructor)
            .PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]), note = "Ayşe can help you with the probe." });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var newId = IdOf(created);
        newId.ShouldNotBe(appointment);
        response.Headers.Location!.ToString().ShouldEndWith($"/appointments/{newId}");
        created.GetProperty("slotId").GetGuid().ShouldBe(IdOf(support[0]));
        created.GetProperty("hostId").GetGuid().ShouldBe(assistant);
        created.GetProperty("studentId").GetGuid().ShouldBe(student);
        created.GetProperty("scheduleType").GetString().ShouldBe("SUPPORT");
        created.GetProperty("topic").GetString().ShouldBe(Topic);
        created.GetProperty("location").GetString().ShouldBe("B-101");
        created.GetProperty("status").GetString().ShouldBe("APPROVED");
        created.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(support[0].GetProperty("startsAt").GetDateTimeOffset());

        (await StatusOfAsync(appointment)).ShouldBe("CANCELLED");
        (await StatusOfAsync(newId)).ShouldBe("APPROVED");

        // The student sees both: the old one CANCELLED, the new support appointment APPROVED.
        var mine = await api.CreateClientAs(Roles.Student, student).GetFromJsonAsync<JsonElement[]>("/api/v1/appointments/my");
        mine!.Single(a => IdOf(a) == appointment).GetProperty("status").GetString().ShouldBe("CANCELLED");
        mine!.Single(a => IdOf(a) == newId).GetProperty("status").GetString().ShouldBe("APPROVED");

        // The history of the old appointment keeps the note as the reason (FR-M2-09).
        await using (var scope = api.CreateScope())
        {
            var history = await scope.ServiceProvider.GetRequiredService<BookingDbContext>().StatusChanges.AsNoTracking()
                .Where(s => s.ReservationId == appointment).OrderBy(s => s.Id).ToListAsync();
            history[^1].Reason.ShouldBe("Ayşe can help you with the probe.");
            history[^1].ChangedBy.ShouldBe(instructor);
        }

        // Exactly one notification: APPOINTMENT_REDIRECTED for the new appointment (no extra "cancelled" one).
        var notifications = await api.CreateClientAs(Roles.Student, student).GetFromJsonAsync<JsonElement[]>("/api/v1/notifications");
        notifications!.Length.ShouldBe(1);
        notifications[0].GetProperty("type").GetString().ShouldBe("APPOINTMENT_REDIRECTED");
        notifications[0].GetProperty("reservationId").GetGuid().ShouldBe(newId);
    }

    [Fact]
    public async Task The_old_office_hour_slot_is_free_again_after_the_redirect()
    {
        var (instructor, _, appointment, _, support) = await ArrangeAsync();
        (await api.CreateClientAs(Roles.Instructor, instructor).PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]) }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = api.CreateScope();
        var oldSlot = (await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Reservations.AsNoTracking()
            .SingleAsync(r => r.Id == appointment)).ResourceId;
        var other = await NewStudentAsync();
        var rebook = await api.CreateClientAs(Roles.Student, other)
            .PostAsJsonAsync("/api/v1/appointments", new { slotId = oldSlot, topic = Topic });
        rebook.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_booked_support_slot_is_409_NO_AVAILABLE_SLOT_and_the_old_appointment_stays_APPROVED()
    {
        var (instructor, _, appointment, _, support) = await ArrangeAsync();
        await BookAsync(await NewStudentAsync(), support[0]); // someone else was faster

        var response = await api.CreateClientAs(Roles.Instructor, instructor)
            .PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]) });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("NO_AVAILABLE_SLOT");
        (await StatusOfAsync(appointment)).ShouldBe("APPROVED");
    }

    [Fact]
    public async Task Another_instructors_appointment_is_403_and_stays_APPROVED()
    {
        var (_, _, appointment, _, support) = await ArrangeAsync();

        var response = await api.CreateClientAs(Roles.Instructor)
            .PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]) });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(response)).ShouldBe("FORBIDDEN");
        (await StatusOfAsync(appointment)).ShouldBe("APPROVED");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Only_an_instructor_may_redirect(string role)
    {
        var (_, _, appointment, _, support) = await ArrangeAsync();

        var response = await api.CreateClientAs(role).PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]) });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_support_appointment_cannot_be_redirected_by_an_instructor()
    {
        var (instructor, student, _, _, support) = await ArrangeAsync();
        var supportAppointment = await BookAsync(student, support[0]);

        var response = await api.CreateClientAs(Roles.Instructor, instructor)
            .PostAsJsonAsync(Url(supportAppointment), new { targetSlotId = IdOf(support[1]) });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_target_that_is_not_a_support_slot_is_400_VALIDATION_ERROR()
    {
        var (instructor, _, appointment, _, _) = await ArrangeAsync();
        var otherOfficeSlot = (await OfficeSlotsAsync(Guid.NewGuid()))[0];

        var response = await api.CreateClientAs(Roles.Instructor, instructor)
            .PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(otherOfficeSlot) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("VALIDATION_ERROR");
        (await StatusOfAsync(appointment)).ShouldBe("APPROVED");
    }

    [Fact]
    public async Task A_cancelled_appointment_is_409_INVALID_STATE_TRANSITION()
    {
        var (instructor, student, appointment, _, support) = await ArrangeAsync();
        (await api.CreateClientAs(Roles.Student, student).PostAsync($"/api/v1/reservations/{appointment}/cancel", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await api.CreateClientAs(Roles.Instructor, instructor)
            .PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]) });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task Unknown_appointment_or_target_slot_is_404()
    {
        var (instructor, _, appointment, _, support) = await ArrangeAsync();
        var client = api.CreateClientAs(Roles.Instructor, instructor);

        (await client.PostAsJsonAsync(Url(Guid.NewGuid()), new { targetSlotId = IdOf(support[0]) })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PostAsJsonAsync(Url(appointment), new { targetSlotId = Guid.NewGuid() })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await StatusOfAsync(appointment)).ShouldBe("APPROVED");
    }

    [Fact]
    public async Task Missing_target_or_a_note_over_500_characters_is_400_VALIDATION_ERROR()
    {
        var (instructor, _, appointment, _, support) = await ArrangeAsync();
        var client = api.CreateClientAs(Roles.Instructor, instructor);

        var missing = await client.PostAsJsonAsync(Url(appointment), new { note = "no target" });
        var longNote = await client.PostAsJsonAsync(Url(appointment), new { targetSlotId = IdOf(support[0]), note = new string('x', 501) });

        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(missing)).ShouldBe("VALIDATION_ERROR");
        longNote.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(longNote)).ShouldBe("VALIDATION_ERROR");
        (await StatusOfAsync(appointment)).ShouldBe("APPROVED");
    }
}
