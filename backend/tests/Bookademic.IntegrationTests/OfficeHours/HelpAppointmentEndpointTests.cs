using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.OfficeHours;

/// <summary>
/// US-22 (#26), FR-M4-09: POST /appointments with relatedReservationId against a real PostgreSQL.
/// The lab reservation is inserted directly, so the tests need no lab approval or training.
/// </summary>
[Collection(ApiCollection.Name)]
public class HelpAppointmentEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/appointments";
    private static readonly DateTimeOffset InTenDays =
        new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(10).AddHours(7);

    private static Guid IdOf(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.ToString("O"));

    private static object Body(Guid slotId, Guid relatedReservationId) =>
        new { slotId, topic = "The probe shows no signal.", relatedReservationId };

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe(code);
    }

    private async Task<Guid> InsertLabReservationAsync(Guid ownerId, ReservationStatus status)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, Guid.NewGuid(), ownerId,
            InTenDays, InTenDays.AddHours(2), "integration test", status);
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    /// <summary>A free future slot of a new weekly hour of a new host.</summary>
    private async Task<JsonElement> NewSlotAsync(Guid hostId, string role = Roles.ResearchAssistant, string type = "SUPPORT")
    {
        var host = api.CreateClientAs(role, hostId);
        var created = await host.PostAsJsonAsync("/api/v1/office-hours",
            new { type, dayOfWeek = "MONDAY", startTime = "10:00", endTime = "12:00", slotMinutes = 30, location = "B-204" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = IdOf(await created.Content.ReadFromJsonAsync<JsonElement>());

        var from = DateTimeOffset.UtcNow.AddDays(1);
        return (await host.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/office-hours/{id}/slots?from={Q(from)}&to={Q(from.AddDays(14))}"))![0];
    }

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.CHECKED_IN)]
    public async Task Help_appointment_keeps_the_reservation_and_the_assistant_can_read_it(ReservationStatus status)
    {
        var studentId = Guid.NewGuid();
        var assistantId = Guid.NewGuid();
        var reservationId = await InsertLabReservationAsync(studentId, status);
        var slot = await NewSlotAsync(assistantId);
        var student = api.CreateClientAs(Roles.Student, studentId);

        var response = await student.PostAsJsonAsync(Url, Body(IdOf(slot), reservationId));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        created.GetProperty("status").GetString().ShouldBe("APPROVED");
        created.GetProperty("scheduleType").GetString().ShouldBe("SUPPORT");
        created.GetProperty("relatedReservationId").GetGuid().ShouldBe(reservationId);

        // Student: the stored link is returned in the list.
        var mine = await student.GetFromJsonAsync<JsonElement[]>($"{Url}/my");
        mine!.Single().GetProperty("relatedReservationId").GetGuid().ShouldBe(reservationId);

        // Assistant: the link is in the day list, and the reservation (device and time) may be read.
        var assistant = api.CreateClientAs(Roles.ResearchAssistant, assistantId);
        var date = slot.GetProperty("startsAt").GetDateTimeOffset().ToOffset(TimeSpan.FromHours(3)).ToString("yyyy-MM-dd");
        var incoming = await assistant.GetFromJsonAsync<JsonElement[]>($"{Url}/incoming?date={date}");
        incoming!.Single().GetProperty("relatedReservationId").GetGuid().ShouldBe(reservationId);
        (await assistant.GetAsync($"/api/v1/reservations/{reservationId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pending_or_someone_elses_reservation_is_403_and_the_slot_stays_free()
    {
        var studentId = Guid.NewGuid();
        var slotId = IdOf(await NewSlotAsync(Guid.NewGuid()));
        var student = api.CreateClientAs(Roles.Student, studentId);
        var pending = await InsertLabReservationAsync(studentId, ReservationStatus.PENDING);
        var someoneElses = await InsertLabReservationAsync(Guid.NewGuid(), ReservationStatus.APPROVED);
        var approved = await InsertLabReservationAsync(studentId, ReservationStatus.APPROVED);

        await ShouldBeProblem(await student.PostAsJsonAsync(Url, Body(slotId, pending)), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ShouldBeProblem(await student.PostAsJsonAsync(Url, Body(slotId, someoneElses)), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Nothing was booked: the same slot can still be used.
        (await student.PostAsJsonAsync(Url, Body(slotId, approved))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Help_in_an_office_hour_is_400()
    {
        var studentId = Guid.NewGuid();
        var slotId = IdOf(await NewSlotAsync(Guid.NewGuid(), Roles.Instructor, "OFFICE_HOUR"));
        var reservationId = await InsertLabReservationAsync(studentId, ReservationStatus.APPROVED);

        await ShouldBeProblem(await api.CreateClientAs(Roles.Student, studentId).PostAsJsonAsync(Url, Body(slotId, reservationId)),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }
}
