using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>
/// US-04 (#8) against the real API and PostgreSQL: the ADR-0003 events become rows in identity.notifications,
/// and GET /notifications returns only the caller's rows, newest first (FR-M1-07, FR-M1-08).
/// </summary>
[Collection(ApiCollection.Name)]
public class NotificationsTests(ApiFactory api)
{
    private const string Url = "/api/v1/notifications";
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    private async Task<Guid> AddUserAsync(string name = "Ayşe Yılmaz")
    {
        var user = User.RegisterStudent($"notif-{Guid.NewGuid():N}@ankarabilim.edu.tr", name, DateTimeOffset.UtcNow);
        user.SetPasswordHash("not-used-in-these-tests");
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A PENDING lab request, as POST /reservations writes it (row + creation history row).</summary>
    private async Task<Guid> InsertPendingAsync(Guid ownerId, ReservationKind kind = ReservationKind.LAB,
        ReservationStatus status = ReservationStatus.PENDING)
    {
        var reservation = new Reservation(Guid.NewGuid(), kind, Guid.NewGuid(), ownerId, Tomorrow10, Tomorrow10.AddHours(1),
            "integration test", status);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task PublishAsync<TEvent>(TEvent e) where TEvent : notnull
    {
        await using var scope = api.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(e);
    }

    private async Task<JsonElement[]> ListAsync(Guid userId, string query = "")
    {
        var response = await api.CreateClientAs(Roles.Student, userId).GetAsync(Url + query);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone().EnumerateArray().ToArray();
    }

    private async Task<int> CountRowsAsync(Guid userId)
    {
        await using var scope = api.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Notifications.CountAsync(n => n.UserId == userId);
    }

    // ---- reservation status changes (US-08 endpoints) ---------------------------------------------

    [Fact]
    public async Task Approving_a_lab_request_creates_exactly_one_RESERVATION_APPROVED_for_the_owner()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner);

        (await api.CreateClientAs(Roles.ResearchAssistant).PostAsync($"/api/v1/reservations/{id}/approve", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var item = (await ListAsync(owner)).ShouldHaveSingleItem();
        item.GetProperty("type").GetString().ShouldBe("RESERVATION_APPROVED");
        item.GetProperty("reservationId").GetGuid().ShouldBe(id);
        item.GetProperty("read").GetBoolean().ShouldBeFalse();
        item.GetProperty("message").GetString()!.ShouldStartWith("Your lab reservation for ");
        item.GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);
        item.GetProperty("createdAt").GetDateTimeOffset().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Rejecting_creates_RESERVATION_REJECTED_with_the_reason()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner);

        (await api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync($"/api/v1/reservations/{id}/reject",
            new { reason = "Device is booked for a course" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var item = (await ListAsync(owner)).ShouldHaveSingleItem();
        item.GetProperty("type").GetString().ShouldBe("RESERVATION_REJECTED");
        item.GetProperty("message").GetString()!.ShouldEndWith("Reason: Device is booked for a course");
    }

    [Fact]
    public async Task A_failed_transition_creates_no_notification()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner, status: ReservationStatus.APPROVED);

        (await api.CreateClientAs(Roles.ResearchAssistant).PostAsync($"/api/v1/reservations/{id}/approve", null))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await CountRowsAsync(owner)).ShouldBe(0);
    }

    [Fact]
    public async Task A_notification_that_cannot_be_written_does_not_undo_the_approval()
    {
        // The owner has no account row, so the notification insert is skipped (FK → users.id); the request still succeeds.
        var unknownOwner = Guid.NewGuid();
        var id = await InsertPendingAsync(unknownOwner);
        var client = api.CreateClientAs(Roles.ResearchAssistant);

        (await client.PostAsync($"/api/v1/reservations/{id}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = api.CreateScope();
        var booking = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        (await booking.GetAsync(id))!.Status.ShouldBe(ReservationStatus.APPROVED);
        (await CountRowsAsync(unknownOwner)).ShouldBe(0);
    }

    // ---- events of M4 and M3 ----------------------------------------------------------------------

    [Fact]
    public async Task Day_cancellation_with_3_appointments_creates_3_OFFICE_HOUR_CANCELLED_and_no_RESERVATION_CANCELLED()
    {
        var students = new[] { await AddUserAsync(), await AddUserAsync(), await AddUserAsync() };
        var appointments = new List<Guid>();
        foreach (var s in students)
            appointments.Add(await InsertPendingAsync(s, ReservationKind.APPOINTMENT, ReservationStatus.APPROVED));

        // What US-20 causes: one ReservationStatusChanged per appointment with cause DAY_CANCELLED (published by M2's
        // CancelAsync, US-09), then the day event. Only the day event may turn into notifications.
        var host = Guid.NewGuid();
        foreach (var (student, id) in students.Zip(appointments))
            await PublishAsync(new ReservationStatusChanged(id, ReservationKind.APPOINTMENT, Guid.NewGuid(), student,
                ReservationStatus.APPROVED, ReservationStatus.CANCELLED, host, Cause.DAY_CANCELLED, "Faculty meeting", DateTimeOffset.UtcNow));
        await PublishAsync(new OfficeHourDayCancelled(Guid.NewGuid(), host, DateOnly.FromDateTime(Tomorrow10.UtcDateTime),
            "Faculty meeting", appointments, students, DateTimeOffset.UtcNow));

        foreach (var (student, appointment) in students.Zip(appointments))
        {
            var item = (await ListAsync(student)).ShouldHaveSingleItem();
            item.GetProperty("type").GetString().ShouldBe("OFFICE_HOUR_CANCELLED");
            item.GetProperty("reservationId").GetGuid().ShouldBe(appointment);
        }
    }

    [Fact]
    public async Task Training_granted_notifies_the_approving_instructors()
    {
        var student = await AddUserAsync("Ayşe Yılmaz");
        var instructor = await AddUserAsync("Dr. Can Kaya");

        await PublishAsync(new TrainingGranted(Guid.NewGuid(), student, "3D_PRINTER", Guid.NewGuid(), [instructor], DateTimeOffset.UtcNow));

        var item = (await ListAsync(instructor)).ShouldHaveSingleItem();
        item.GetProperty("type").GetString().ShouldBe("TRAINING_GRANTED");
        item.GetProperty("message").GetString()!.ShouldStartWith("Ayşe Yılmaz completed the 3D_PRINTER training");
        (await ListAsync(student)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Redirection_notifies_the_student()
    {
        var student = await AddUserAsync();
        var newAppointment = await InsertPendingAsync(student, ReservationKind.APPOINTMENT, ReservationStatus.APPROVED);

        await PublishAsync(new AppointmentRedirected(Guid.NewGuid(), newAppointment, student, Guid.NewGuid(), DateTimeOffset.UtcNow));

        (await ListAsync(student)).ShouldHaveSingleItem().GetProperty("type").GetString().ShouldBe("APPOINTMENT_REDIRECTED");
    }

    // ---- GET /notifications -----------------------------------------------------------------------

    [Fact]
    public async Task List_is_only_the_callers_newest_first_and_unreadOnly_filters()
    {
        var me = await AddUserAsync();
        var other = await AddUserAsync();
        await PublishAsync(new TrainingGranted(Guid.NewGuid(), other, "3D_PRINTER", Guid.NewGuid(), [me, other], DateTimeOffset.UtcNow));
        await Task.Delay(20);
        await PublishAsync(new AppointmentRedirected(Guid.NewGuid(), Guid.NewGuid(), me, Guid.NewGuid(), DateTimeOffset.UtcNow));

        var mine = await ListAsync(me);
        mine.Select(n => n.GetProperty("type").GetString()).ShouldBe(["APPOINTMENT_REDIRECTED", "TRAINING_GRANTED"]);
        (await ListAsync(other)).ShouldHaveSingleItem();

        // Mark one as read in the database (the contract has no endpoint for it yet).
        await using (var scope = api.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE identity.notifications SET read = true WHERE user_id = {me} AND type = 'TRAINING_GRANTED'");
        }

        (await ListAsync(me, "?unreadOnly=true")).ShouldHaveSingleItem().GetProperty("type").GetString().ShouldBe("APPOINTMENT_REDIRECTED");
        (await ListAsync(me, "?unreadOnly=false")).Length.ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await api.CreateClient().GetAsync(Url);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Every_signed_in_role_can_read_its_notifications(string role)
    {
        var response = await api.CreateClientAs(role).GetAsync(Url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task The_type_CHECK_constraint_lists_exactly_the_OpenAPI_values()
    {
        // Writing every enum value proves the C# enum and ck_notifications_type agree.
        var me = await AddUserAsync();
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        foreach (var type in Enum.GetValues<NotificationType>())
            db.Notifications.Add(new Notification(me, type, type.ToString(), null, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        (await CountRowsAsync(me)).ShouldBe(6);
    }
}
