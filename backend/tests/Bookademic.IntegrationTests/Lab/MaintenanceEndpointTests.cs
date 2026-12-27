using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-16 (#20), FR-M3-11: POST and DELETE /resources/{resourceId}/maintenance against a real PostgreSQL.
/// Every acceptance criterion of the backlog has at least one test here (DoD): reason required, future reservations
/// cancelled and counted, owners notified (US-04), a device in maintenance cannot be reserved (409), maintenance can be ended.
/// The database is shared by all tests, so every test creates its own resource, users and reservations.
/// </summary>
[Collection(ApiCollection.Name)]
public class MaintenanceEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/resources";
    private const string Category = "Oscilloscope";
    private const string Reason = "Calibration of the probe";

    // Always in the future, on the hour (10:00 Istanbul = 07:00 UTC).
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

    private static string MaintenanceUrl(Guid resourceId) => $"{Url}/{resourceId}/maintenance";

    private Task<HttpResponseMessage> StartAsync(Guid resourceId, string? reason = Reason, string role = Roles.ResearchAssistant) =>
        api.CreateClientAs(role).PostAsJsonAsync(MaintenanceUrl(resourceId), new { reason });

    // ---- test data, written directly with the module DbContexts ---------------------------------

    private async Task<Guid> NewResourceAsync()
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var resource = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, Category, "B-204 Electronics Lab", null);
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        return resource.Id;
    }

    /// <summary>A student account, so the US-04 notification can be stored (identity.notifications.user_id → users.id).</summary>
    private async Task<Guid> NewStudentAsync()
    {
        var user = User.RegisterStudent($"maint-{Guid.NewGuid():N}@ankarabilim.edu.tr", "Ayşe Yılmaz", DateTimeOffset.UtcNow);
        user.SetPasswordHash("not-used-in-these-tests");
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A lab reservation in any status, as the engine writes it (row + creation history row).</summary>
    private async Task<Guid> InsertReservationAsync(Guid resourceId, Guid ownerId, DateTimeOffset start, ReservationStatus status)
    {
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, resourceId, ownerId, start, start.AddHours(1),
            "integration test", status);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<ReservationStatus> StatusOfAsync(Guid reservationId)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        return (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservationId)).Status;
    }

    private async Task<Resource> ResourceOfAsync(Guid resourceId)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        return await db.Resources.AsNoTracking().SingleAsync(r => r.Id == resourceId);
    }

    private async Task<List<Notification>> NotificationsOfAsync(Guid userId)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Notifications.AsNoTracking().Where(n => n.UserId == userId).ToListAsync();
    }

    // ---- POST /resources/{id}/maintenance -------------------------------------------------------

    [Fact]
    public async Task Research_assistant_starts_maintenance_200_MAINTENANCE_and_count_0_without_reservations()
    {
        var resourceId = await NewResourceAsync();

        var response = await StartAsync(resourceId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("cancelledReservations").GetInt32().ShouldBe(0);
        body.GetProperty("resource").GetProperty("id").GetGuid().ShouldBe(resourceId);
        body.GetProperty("resource").GetProperty("status").GetString().ShouldBe("MAINTENANCE");

        var stored = await ResourceOfAsync(resourceId);
        stored.Status.ShouldBe(ResourceStatus.MAINTENANCE);
        stored.MaintenanceReason.ShouldBe(Reason);
    }

    [Fact]
    public async Task Future_PENDING_and_APPROVED_reservations_are_cancelled_and_counted_others_are_kept()
    {
        var resourceId = await NewResourceAsync();
        var owner = await NewStudentAsync();
        var pending = await InsertReservationAsync(resourceId, owner, Tomorrow10, ReservationStatus.PENDING);
        var approved = await InsertReservationAsync(resourceId, owner, Tomorrow10.AddHours(2), ReservationStatus.APPROVED);
        var started = await InsertReservationAsync(resourceId, owner, DateTimeOffset.UtcNow.AddMinutes(-30), ReservationStatus.APPROVED);
        var rejected = await InsertReservationAsync(resourceId, owner, Tomorrow10.AddHours(4), ReservationStatus.REJECTED);
        var otherResource = await NewResourceAsync();
        var elsewhere = await InsertReservationAsync(otherResource, owner, Tomorrow10, ReservationStatus.APPROVED);

        var response = await StartAsync(resourceId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("cancelledReservations").GetInt32().ShouldBe(2);
        (await StatusOfAsync(pending)).ShouldBe(ReservationStatus.CANCELLED);
        (await StatusOfAsync(approved)).ShouldBe(ReservationStatus.CANCELLED);
        (await StatusOfAsync(started)).ShouldBe(ReservationStatus.APPROVED);     // already started: kept
        (await StatusOfAsync(rejected)).ShouldBe(ReservationStatus.REJECTED);
        (await StatusOfAsync(elsewhere)).ShouldBe(ReservationStatus.APPROVED);   // another device: untouched
    }

    [Fact]
    public async Task Each_cancellation_has_a_history_row_with_the_reason_and_the_caller()
    {
        var resourceId = await NewResourceAsync();
        var owner = await NewStudentAsync();
        var reservationId = await InsertReservationAsync(resourceId, owner, Tomorrow10, ReservationStatus.APPROVED);
        var assistantId = Guid.NewGuid();

        (await api.CreateClientAs(Roles.ResearchAssistant, assistantId)
                .PostAsJsonAsync(MaintenanceUrl(resourceId), new { reason = $"  {Reason}  " }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var change = await db.StatusChanges.AsNoTracking()
            .SingleAsync(s => s.ReservationId == reservationId && s.ToStatus == ReservationStatus.CANCELLED);
        change.FromStatus.ShouldBe(ReservationStatus.APPROVED);
        change.ChangedBy.ShouldBe(assistantId);
        change.Reason.ShouldBe(Reason);   // trimmed
    }

    [Fact]
    public async Task Owners_of_cancelled_reservations_get_one_RESERVATION_CANCELLED_each()
    {
        var resourceId = await NewResourceAsync();
        var first = await NewStudentAsync();
        var second = await NewStudentAsync();
        await InsertReservationAsync(resourceId, first, Tomorrow10, ReservationStatus.PENDING);
        await InsertReservationAsync(resourceId, second, Tomorrow10.AddHours(2), ReservationStatus.APPROVED);

        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var owner in new[] { first, second })
        {
            var notification = (await NotificationsOfAsync(owner)).ShouldHaveSingleItem();
            notification.Type.ShouldBe(NotificationType.RESERVATION_CANCELLED);
            notification.Message.ShouldContain("because the device or room is in maintenance");
        }
    }

    [Fact]
    public async Task Admin_can_start_maintenance()
    {
        var resourceId = await NewResourceAsync();

        (await StartAsync(resourceId, role: Roles.Admin)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Secretary)]
    public async Task Other_roles_get_403_and_nothing_changes(string role)
    {
        var resourceId = await NewResourceAsync();
        var owner = await NewStudentAsync();
        var reservationId = await InsertReservationAsync(resourceId, owner, Tomorrow10, ReservationStatus.APPROVED);

        await ShouldBeProblem(await StartAsync(resourceId, role: role), HttpStatusCode.Forbidden, "FORBIDDEN");

        (await ResourceOfAsync(resourceId)).Status.ShouldBe(ResourceStatus.AVAILABLE);
        (await StatusOfAsync(reservationId)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task Without_a_token_401()
    {
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClient().PostAsJsonAsync(MaintenanceUrl(resourceId), new { reason = Reason });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abcd")]          // 4 characters
    [InlineData("   abcd   ")]    // 4 characters after trimming
    public async Task Reason_shorter_than_5_characters_is_400_and_nothing_changes(string? reason)
    {
        var resourceId = await NewResourceAsync();
        var owner = await NewStudentAsync();
        var reservationId = await InsertReservationAsync(resourceId, owner, Tomorrow10, ReservationStatus.APPROVED);

        await ShouldBeProblem(await StartAsync(resourceId, reason), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        (await ResourceOfAsync(resourceId)).Status.ShouldBe(ResourceStatus.AVAILABLE);
        (await StatusOfAsync(reservationId)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task Reason_longer_than_500_characters_is_400()
    {
        var resourceId = await NewResourceAsync();

        await ShouldBeProblem(await StartAsync(resourceId, new string('x', 501)), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Reason_of_exactly_5_and_500_characters_is_accepted()
    {
        (await StartAsync(await NewResourceAsync(), "abcde")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StartAsync(await NewResourceAsync(), new string('x', 500))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_resource_is_404()
    {
        await ShouldBeProblem(await StartAsync(Guid.NewGuid()), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Already_in_maintenance_is_409_RESOURCE_IN_MAINTENANCE_and_the_first_reason_stays()
    {
        var resourceId = await NewResourceAsync();
        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldBeProblem(await StartAsync(resourceId, "Another reason"), HttpStatusCode.Conflict, "RESOURCE_IN_MAINTENANCE");

        (await ResourceOfAsync(resourceId)).MaintenanceReason.ShouldBe(Reason);
    }

    [Fact]
    public async Task A_device_in_maintenance_cannot_be_reserved_409_RESOURCE_IN_MAINTENANCE()
    {
        var resourceId = await NewResourceAsync();
        var studentId = Guid.NewGuid();
        await using (var scope = api.CreateScope())
        {
            // The student is otherwise eligible: active lab approval and training for the category (US-06 rules).
            var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            db.LabApprovals.Add(new LabApproval(Guid.NewGuid(), studentId, Guid.NewGuid(), Guid.NewGuid(), Category, today.AddDays(30)));
            db.TrainingAuthorizations.Add(new TrainingAuthorization(Guid.NewGuid(), studentId, Category, Guid.NewGuid(), Guid.NewGuid(), today.AddDays(120)));
            await db.SaveChangesAsync();
        }
        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await api.CreateClientAs(Roles.Student, studentId).PostAsJsonAsync("/api/v1/reservations",
            new { resourceId, startsAt = Tomorrow10, endsAt = Tomorrow10.AddHours(1), purpose = "Thesis measurements" });

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "RESOURCE_IN_MAINTENANCE");
    }

    // ---- DELETE /resources/{id}/maintenance -----------------------------------------------------

    [Fact]
    public async Task Ending_maintenance_returns_200_AVAILABLE_and_clears_the_reason()
    {
        var resourceId = await NewResourceAsync();
        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await api.CreateClientAs(Roles.ResearchAssistant).DeleteAsync(MaintenanceUrl(resourceId));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        body.GetProperty("id").GetGuid().ShouldBe(resourceId);
        body.GetProperty("status").GetString().ShouldBe("AVAILABLE");
        var stored = await ResourceOfAsync(resourceId);
        stored.Status.ShouldBe(ResourceStatus.AVAILABLE);
        stored.MaintenanceReason.ShouldBeNull();
    }

    [Fact]
    public async Task Cancelled_reservations_stay_cancelled_after_maintenance_ends()
    {
        var resourceId = await NewResourceAsync();
        var owner = await NewStudentAsync();
        var reservationId = await InsertReservationAsync(resourceId, owner, Tomorrow10, ReservationStatus.APPROVED);
        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await api.CreateClientAs(Roles.Admin).DeleteAsync(MaintenanceUrl(resourceId))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await StatusOfAsync(reservationId)).ShouldBe(ReservationStatus.CANCELLED);
    }

    [Fact]
    public async Task Ending_maintenance_of_an_available_resource_is_200_and_changes_nothing()
    {
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClientAs(Roles.ResearchAssistant).DeleteAsync(MaintenanceUrl(resourceId));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("status").GetString().ShouldBe("AVAILABLE");
    }

    [Fact]
    public async Task A_student_cannot_end_maintenance_403()
    {
        var resourceId = await NewResourceAsync();
        (await StartAsync(resourceId)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldBeProblem(await api.CreateClientAs(Roles.Student).DeleteAsync(MaintenanceUrl(resourceId)),
            HttpStatusCode.Forbidden, "FORBIDDEN");

        (await ResourceOfAsync(resourceId)).Status.ShouldBe(ResourceStatus.MAINTENANCE);
    }

    [Fact]
    public async Task Ending_maintenance_of_an_unknown_resource_is_404()
    {
        await ShouldBeProblem(await api.CreateClientAs(Roles.ResearchAssistant).DeleteAsync(MaintenanceUrl(Guid.NewGuid())),
            HttpStatusCode.NotFound, "NOT_FOUND");
    }
}
