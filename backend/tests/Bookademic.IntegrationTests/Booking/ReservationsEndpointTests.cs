using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-06 (#10): POST /reservations and GET /reservations/{id} against a real PostgreSQL.
/// Every acceptance criterion of the backlog has at least one test here (DoD).
/// The database is shared by all tests, so every test creates its own resource and student.
/// US-07 (Mirac) adds the full boundary and concurrency matrix on top of this.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReservationsEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/reservations";
    private const string Category = "Oscilloscope";

    // Always in the future, on the hour, so intervals are easy to read.
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    private static object Body(Guid resourceId, DateTimeOffset start, DateTimeOffset end, string? purpose = "Thesis measurements") =>
        new { resourceId, startsAt = start, endsAt = end, purpose };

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

    // ---- test data, written directly with the module DbContexts ---------------------------------

    private async Task<Guid> NewResourceAsync(string category = Category, bool inMaintenance = false)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var resource = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, category, "B-204 Electronics Lab", null);
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        if (inMaintenance) // the maintenance endpoint comes with US-16
            await db.Database.ExecuteSqlAsync($"UPDATE lab.resources SET status = 'MAINTENANCE' WHERE id = {resource.Id}");
        return resource.Id;
    }

    private async Task GrantAsync(Guid studentId, string category = Category, bool approval = true, bool training = true,
        int approvalDaysLeft = 30)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (approval)
        {
            if (approvalDaysLeft >= 0)
                db.LabApprovals.Add(new LabApproval(Guid.NewGuid(), studentId, Guid.NewGuid(), Guid.NewGuid(), category, today.AddDays(approvalDaysLeft)));
            else // an expired approval: the CHECK compares with created_at, so it must have been created before it expired
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO lab.lab_approvals (id, student_id, instructor_id, appointment_id, device_category, expires_on, created_at)
                    VALUES ({Guid.NewGuid()}, {studentId}, {Guid.NewGuid()}, {Guid.NewGuid()}, {category}, {today.AddDays(approvalDaysLeft)}, now() - interval '60 days')
                    """);
        }
        if (training)
            db.TrainingAuthorizations.Add(new TrainingAuthorization(Guid.NewGuid(), studentId, category, Guid.NewGuid(), Guid.NewGuid(), today.AddDays(120)));
        await db.SaveChangesAsync();
    }

    /// <summary>A student with approval and training for <see cref="Category"/>, and a device of that category.</summary>
    private async Task<(Guid StudentId, Guid ResourceId, HttpClient Client)> EligibleStudentAsync()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId);
        var resourceId = await NewResourceAsync();
        return (studentId, resourceId, api.CreateClientAs(Roles.Student, studentId));
    }

    // ---- success -----------------------------------------------------------------------------------

    [Fact]
    public async Task Eligible_student_gets_201_PENDING_with_Location_header()
    {
        var (studentId, resourceId, client) = await EligibleStudentAsync();

        var response = await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(2)));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        var id = body.GetProperty("id").GetGuid();
        body.GetProperty("kind").GetString().ShouldBe("LAB");
        body.GetProperty("status").GetString().ShouldBe("PENDING");
        body.GetProperty("resourceId").GetGuid().ShouldBe(resourceId);
        body.GetProperty("ownerId").GetGuid().ShouldBe(studentId);
        body.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Tomorrow10);
        body.GetProperty("endsAt").GetDateTimeOffset().ShouldBe(Tomorrow10.AddHours(2));
        body.GetProperty("purpose").GetString().ShouldBe("Thesis measurements");
        response.Headers.Location?.ToString().ShouldBe($"/api/v1/reservations/{id}");
    }

    [Fact]
    public async Task Creation_writes_the_first_history_row_null_to_PENDING()
    {
        var (studentId, resourceId, client) = await EligibleStudentAsync();
        var response = await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        var id = (await JsonOf(response)).GetProperty("id").GetGuid();

        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var history = await db.StatusChanges.Where(s => s.ReservationId == id).ToListAsync();
        history.Count.ShouldBe(1);
        history[0].FromStatus.ShouldBeNull();
        history[0].ToStatus.ShouldBe(Bookademic.Booking.Contracts.ReservationStatus.PENDING);
        history[0].ChangedBy.ShouldBe(studentId);
    }

    // ---- 400 ---------------------------------------------------------------------------------------

    [Fact]
    public async Task End_before_start_is_400_INVALID_INTERVAL()
    {
        var (_, resourceId, client) = await EligibleStudentAsync();
        var response = await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10.AddHours(2), Tomorrow10));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "INVALID_INTERVAL");
    }

    [Fact]
    public async Task Start_in_the_past_is_400_INVALID_INTERVAL()
    {
        var (_, resourceId, client) = await EligibleStudentAsync();
        var yesterday = Tomorrow10.AddDays(-2);
        var response = await client.PostAsJsonAsync(Url, Body(resourceId, yesterday, yesterday.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "INVALID_INTERVAL");
    }

    [Fact]
    public async Task Missing_resourceId_is_400_VALIDATION_ERROR()
    {
        var response = await api.CreateClientAs(Roles.Student)
            .PostAsJsonAsync(Url, new { startsAt = Tomorrow10, endsAt = Tomorrow10.AddHours(1) });
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Purpose_longer_than_500_characters_is_400_VALIDATION_ERROR()
    {
        var (_, resourceId, client) = await EligibleStudentAsync();
        var response = await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1), new string('x', 501)));
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    // ---- 401 / 403 role ----------------------------------------------------------------------------

    [Fact]
    public async Task Without_token_is_401()
    {
        var response = await api.CreateClient().PostAsJsonAsync(Url, Body(Guid.NewGuid(), Tomorrow10, Tomorrow10.AddHours(1)));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    public async Task Only_students_can_reserve_403_FORBIDDEN(string role)
    {
        var resourceId = await NewResourceAsync();
        var response = await api.CreateClientAs(role).PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    // ---- eligibility (M3 LabEligibilityPolicy) ------------------------------------------------------

    [Fact]
    public async Task Unknown_resource_is_404_NOT_FOUND()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId);
        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(Guid.NewGuid(), Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Device_in_maintenance_is_409_RESOURCE_IN_MAINTENANCE()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId);
        var resourceId = await NewResourceAsync(inMaintenance: true);

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Conflict, "RESOURCE_IN_MAINTENANCE");
    }

    [Fact]
    public async Task No_lab_approval_is_403_LAB_APPROVAL_REQUIRED()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, approval: false);
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "LAB_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task Expired_lab_approval_is_403_LAB_APPROVAL_REQUIRED()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, approvalDaysLeft: -1);
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "LAB_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task Approval_that_ends_before_the_reservation_day_is_403_LAB_APPROVAL_REQUIRED()
    {
        // Valid today, but it ends two days from now; the reservation is a week ahead (finding 2).
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, approvalDaysLeft: 2);
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10.AddDays(6), Tomorrow10.AddDays(6).AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "LAB_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task Approval_is_enough_for_a_reservation_on_its_last_day()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, approvalDaysLeft: 2);
        var resourceId = await NewResourceAsync();

        // Tomorrow10 + 1 day = 10:00 Istanbul on the approval's expiry day.
        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10.AddDays(1), Tomorrow10.AddDays(1).AddHours(1)));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Approval_for_another_category_does_not_count()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, category: "Signal generator");
        var resourceId = await NewResourceAsync(); // Oscilloscope

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "LAB_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task No_training_is_403_TRAINING_REQUIRED()
    {
        var studentId = Guid.NewGuid();
        await GrantAsync(studentId, training: false);
        var resourceId = await NewResourceAsync();

        var response = await api.CreateClientAs(Roles.Student, studentId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "TRAINING_REQUIRED");
    }

    // ---- overlap -----------------------------------------------------------------------------------

    [Fact]
    public async Task Overlapping_the_pending_reservation_of_another_student_is_409_SLOT_UNAVAILABLE()
    {
        var (_, resourceId, first) = await EligibleStudentAsync();
        (await first.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(2)))).StatusCode.ShouldBe(HttpStatusCode.Created);

        var secondId = Guid.NewGuid();
        await GrantAsync(secondId);
        var response = await api.CreateClientAs(Roles.Student, secondId)
            .PostAsJsonAsync(Url, Body(resourceId, Tomorrow10.AddHours(1), Tomorrow10.AddHours(3)));
        await ShouldBeProblem(response, HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");
    }

    [Fact]
    public async Task Back_to_back_reservations_are_both_201()
    {
        var (_, resourceId, client) = await EligibleStudentAsync();
        (await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10.AddHours(1), Tomorrow10.AddHours(2)))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Parallel_requests_for_the_same_interval_give_one_201_and_one_409()
    {
        var resourceId = await NewResourceAsync();
        var clients = new List<HttpClient>();
        for (var i = 0; i < 2; i++)
        {
            var studentId = Guid.NewGuid();
            await GrantAsync(studentId);
            clients.Add(api.CreateClientAs(Roles.Student, studentId));
        }

        var responses = await Task.WhenAll(clients.Select(c =>
            c.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var loser = responses.Single(r => r.StatusCode != HttpStatusCode.Created);
        await ShouldBeProblem(loser, HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");
    }

    // ---- GET /reservations/{id} --------------------------------------------------------------------

    [Fact]
    public async Task Owner_and_research_assistant_can_read_it_others_get_403()
    {
        var (_, resourceId, owner) = await EligibleStudentAsync();
        var created = await owner.PostAsJsonAsync(Url, Body(resourceId, Tomorrow10, Tomorrow10.AddHours(1)));
        var location = created.Headers.Location!.ToString();

        var mine = await owner.GetAsync(location);
        mine.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(mine)).GetProperty("status").GetString().ShouldBe("PENDING");

        (await api.CreateClientAs(Roles.ResearchAssistant).GetAsync(location)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblem(await api.CreateClientAs(Roles.Student).GetAsync(location), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Unknown_reservation_is_404_NOT_FOUND()
    {
        var response = await api.CreateClientAs(Roles.Student).GetAsync($"{Url}/{Guid.NewGuid()}");
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }
}
