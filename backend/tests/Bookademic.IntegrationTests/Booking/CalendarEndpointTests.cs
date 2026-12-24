using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-10 (#14, FR-M2-11, NFR-PRIV-02): GET /me/calendar against a real PostgreSQL, with the real M3 and M4 describers.
/// Test data is written directly with the module DbContexts; every test uses its own students and resources.
/// </summary>
[Collection(ApiCollection.Name)]
public class CalendarEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/me/calendar";

    // A fixed week far in the future: Monday 4 Mar 2030 00:00 Istanbul.
    private static readonly DateTimeOffset Monday = new(2030, 3, 3, 21, 0, 0, TimeSpan.Zero);

    private static string Range(DateTimeOffset from, DateTimeOffset to) =>
        $"{Url}?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";

    private static string Week => Range(Monday, Monday.AddDays(7));

    private async Task<Guid> LabReservationAsync(Guid studentId, DateTimeOffset start, ReservationStatus status = ReservationStatus.APPROVED)
    {
        await using var scope = api.CreateScope();
        var lab = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var resource = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204 Electronics Lab", null);
        lab.Resources.Add(resource);
        await lab.SaveChangesAsync();
        return await ReservationAsync(ReservationKind.LAB, resource.Id, studentId, start, status);
    }

    private async Task<Guid> AppointmentAsync(Guid studentId, DateTimeOffset start, ScheduleType type, string? category = null)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OfficeHoursDbContext>();
        var hostId = Guid.NewGuid();
        var istanbul = start.ToOffset(TimeSpan.FromHours(3));
        var schedule = new OfficeHourSchedule(Guid.NewGuid(), hostId, type, Weekday.MONDAY,
            TimeOnly.FromDateTime(istanbul.DateTime), TimeOnly.FromDateTime(istanbul.DateTime).AddMinutes(30), 30, "A-312", category);
        var slot = new Slot(Guid.NewGuid(), schedule.Id, hostId, type, start, start.AddMinutes(30));
        db.Schedules.Add(schedule);
        db.Slots.Add(slot);
        await db.SaveChangesAsync();

        var id = await ReservationAsync(ReservationKind.APPOINTMENT, slot.Id, studentId, start, ReservationStatus.APPROVED);
        db.Appointments.Add(new Appointment(id, slot.Id, hostId, studentId, "Questions about the lab report."));
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<Guid> ReservationAsync(ReservationKind kind, Guid resourceId, Guid ownerId, DateTimeOffset start, ReservationStatus status)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var reservation = new Reservation(Guid.NewGuid(), kind, resourceId, ownerId, start, start.AddMinutes(30), null, status);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    [Fact]
    public async Task Student_sees_appointment_training_and_lab_reservation_of_the_week_in_time_order_with_type_and_status()
    {
        var student = Guid.NewGuid();
        var lab = await LabReservationAsync(student, Monday.AddDays(3).AddHours(10), ReservationStatus.PENDING);
        var officeHour = await AppointmentAsync(student, Monday.AddHours(10), ScheduleType.OFFICE_HOUR);
        var training = await AppointmentAsync(student, Monday.AddDays(1).AddHours(11), ScheduleType.TRAINING, "Oscilloscope");

        var entries = await api.CreateClientAs(Roles.Student, student).GetFromJsonAsync<JsonElement[]>(Week) ?? [];

        entries!.Select(e => e.GetProperty("reservationId").GetGuid()).ShouldBe([officeHour, training, lab]);

        entries[0].GetProperty("kind").GetString().ShouldBe("APPOINTMENT");
        entries[0].GetProperty("scheduleType").GetString().ShouldBe("OFFICE_HOUR");
        entries[0].GetProperty("title").GetString().ShouldBe("Office hour – A-312");
        entries[0].GetProperty("status").GetString().ShouldBe("APPROVED");

        entries[1].GetProperty("scheduleType").GetString().ShouldBe("TRAINING");
        entries[1].GetProperty("title").GetString().ShouldBe("Oscilloscope training – A-312");

        entries[2].GetProperty("kind").GetString().ShouldBe("LAB");
        entries[2].GetProperty("title").GetString().ShouldBe("Rigol DS1054Z – B-204 Electronics Lab");
        entries[2].GetProperty("status").GetString().ShouldBe("PENDING");
        entries[2].GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Monday.AddDays(3).AddHours(10));
        entries[2].GetProperty("endsAt").GetDateTimeOffset().ShouldBe(Monday.AddDays(3).AddHours(10).AddMinutes(30));
    }

    [Fact]
    public async Task Another_students_bookings_are_never_returned()
    {
        var student = Guid.NewGuid();
        var other = Guid.NewGuid();
        var mine = await LabReservationAsync(student, Monday.AddHours(9));
        await LabReservationAsync(other, Monday.AddHours(10));
        await AppointmentAsync(other, Monday.AddHours(11), ScheduleType.SUPPORT);

        var entries = await api.CreateClientAs(Roles.Student, student).GetFromJsonAsync<JsonElement[]>(Week);

        entries!.Select(e => e.GetProperty("reservationId").GetGuid()).ShouldBe([mine]);
    }

    [Fact]
    public async Task Bookings_outside_the_selected_week_are_not_returned()
    {
        var student = Guid.NewGuid();
        await LabReservationAsync(student, Monday.AddDays(-1));
        var inWeek = await LabReservationAsync(student, Monday.AddDays(2));
        await LabReservationAsync(student, Monday.AddDays(7));

        var entries = await api.CreateClientAs(Roles.Student, student).GetFromJsonAsync<JsonElement[]>(Week);

        entries!.Select(e => e.GetProperty("reservationId").GetGuid()).ShouldBe([inWeek]);
    }

    [Theory]
    [InlineData("?from=2030-03-04T00:00:00Z")]
    [InlineData("?to=2030-03-04T00:00:00Z")]
    [InlineData("")]
    public async Task Missing_from_or_to_is_400_VALIDATION_ERROR(string query)
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync(Url + query);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("VALIDATION_ERROR");
    }

    [Fact]
    public async Task To_before_from_is_400_INVALID_INTERVAL()
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync(Range(Monday.AddDays(7), Monday));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("INVALID_INTERVAL");
    }

    [Fact]
    public async Task Without_a_token_it_is_401() =>
        (await api.CreateClient().GetAsync(Week)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
}
