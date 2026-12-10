using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-13 (#17): POST and GET /lab-approvals against a real PostgreSQL. Every acceptance criterion has a test (DoD):
/// INSTRUCTOR only; own office-hour appointment, otherwise 403; category and end date required, past end date → 400;
/// linked to the appointment; the research assistant sees it in the lab panel; an expired approval is not valid.
/// </summary>
[Collection(ApiCollection.Name)]
public class LabApprovalsEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/lab-approvals";

    private static DateOnly Today => Istanbul.DateOf(DateTimeOffset.UtcNow);

    private static string NewCategory() => "Cat-" + Guid.NewGuid().ToString("N")[..10];

    private static object Body(Guid appointmentId, string? deviceCategory = "Oscilloscope", DateOnly? expiresOn = null) =>
        new { appointmentId, deviceCategory, expiresOn = (expiresOn ?? Today.AddMonths(2)).ToString("yyyy-MM-dd") };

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

    private Task<AppointmentInfo> OfficeHour(Guid instructor, Guid student, ReservationStatus status = ReservationStatus.APPROVED) =>
        LabAppointmentFixture.CreateAppointmentAsync(api, instructor, student, ScheduleType.OFFICE_HOUR, status);

    private async Task<JsonElement> GrantAsync(Guid instructor, Guid student, string category, DateOnly? expiresOn = null)
    {
        var appointment = await OfficeHour(instructor, student);
        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor)
            .PostAsJsonAsync(Url, Body(appointment.Id, category, expiresOn));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await JsonOf(response);
    }

    // ---- POST /lab-approvals -----------------------------------------------------------------------

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public async Task Instructor_grants_from_own_office_hour_appointment_201(ReservationStatus status)
    {
        var instructor = Guid.NewGuid();
        var student = Guid.NewGuid();
        var appointment = await OfficeHour(instructor, student, status);
        var expiresOn = Today.AddMonths(3);

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor)
            .PostAsJsonAsync(Url, Body(appointment.Id, " Oscilloscope ", expiresOn));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        body.GetProperty("studentId").GetGuid().ShouldBe(student);          // from the appointment, not the body
        body.GetProperty("instructorId").GetGuid().ShouldBe(instructor);
        body.GetProperty("appointmentId").GetGuid().ShouldBe(appointment.Id); // linked to the meeting
        body.GetProperty("deviceCategory").GetString().ShouldBe("Oscilloscope");
        body.GetProperty("expiresOn").GetString().ShouldBe(expiresOn.ToString("yyyy-MM-dd"));
        body.GetProperty("active").GetBoolean().ShouldBeTrue();

        await using var scope = LabAppointmentFixture.App(api).Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var row = await db.LabApprovals.SingleAsync(a => a.Id == body.GetProperty("id").GetGuid());
        row.AppointmentId.ShouldBe(appointment.Id);
        row.StudentId.ShouldBe(student);
    }

    [Fact]
    public async Task An_end_date_of_today_is_allowed()
    {
        var body = await GrantAsync(Guid.NewGuid(), Guid.NewGuid(), NewCategory(), Today);
        body.GetProperty("active").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task An_end_date_in_the_past_is_400_VALIDATION_ERROR()
    {
        var instructor = Guid.NewGuid();
        var appointment = await OfficeHour(instructor, Guid.NewGuid());

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor)
            .PostAsJsonAsync(Url, Body(appointment.Id, expiresOn: Today.AddDays(-1)));

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Theory]
    [InlineData("appointmentId")]
    [InlineData("deviceCategory")]
    [InlineData("expiresOn")]
    public async Task A_missing_field_is_400_VALIDATION_ERROR(string missing)
    {
        var body = new Dictionary<string, object?>
        {
            ["appointmentId"] = Guid.NewGuid(),
            ["deviceCategory"] = "Oscilloscope",
            ["expiresOn"] = Today.AddMonths(1).ToString("yyyy-MM-dd")
        };
        body.Remove(missing);

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor).PostAsJsonAsync(Url, body);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task An_appointment_of_another_instructor_is_403()
    {
        var appointment = await OfficeHour(Guid.NewGuid(), Guid.NewGuid());

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor).PostAsJsonAsync(Url, Body(appointment.Id));

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Theory]
    [InlineData(ScheduleType.SUPPORT)]
    [InlineData(ScheduleType.TRAINING)]
    public async Task An_appointment_that_is_not_an_office_hour_is_403(ScheduleType type)
    {
        var instructor = Guid.NewGuid();
        var appointment = await LabAppointmentFixture.CreateAppointmentAsync(api, instructor, Guid.NewGuid(), type,
            ReservationStatus.APPROVED);

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor).PostAsJsonAsync(Url, Body(appointment.Id));

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    public async Task An_appointment_that_did_not_take_place_is_403(ReservationStatus status)
    {
        var instructor = Guid.NewGuid();
        var appointment = await OfficeHour(instructor, Guid.NewGuid(), status);

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor).PostAsJsonAsync(Url, Body(appointment.Id));

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task An_unknown_appointment_is_404_NOT_FOUND()
    {
        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor).PostAsJsonAsync(Url, Body(Guid.NewGuid()));
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task An_appointment_without_a_reservation_is_404_NOT_FOUND()
    {
        var instructor = Guid.NewGuid();
        var appointment = LabAppointmentFixture.RegisterLookupOnly(instructor, Guid.NewGuid(), ScheduleType.OFFICE_HOUR);

        var response = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor).PostAsJsonAsync(Url, Body(appointment.Id));

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public async Task Only_an_instructor_can_grant_403_FORBIDDEN(string role)
    {
        var response = await LabAppointmentFixture.ClientAs(api, role).PostAsJsonAsync(Url, Body(Guid.NewGuid()));
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await LabAppointmentFixture.Anonymous(api).PostAsJsonAsync(Url, Body(Guid.NewGuid()));
        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // ---- GET /lab-approvals --------------------------------------------------------------------------

    [Fact]
    public async Task Research_assistant_sees_the_approval_in_the_lab_panel()
    {
        var student = Guid.NewGuid();
        var category = NewCategory();
        var granted = await GrantAsync(Guid.NewGuid(), student, category);

        var list = await LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant)
            .GetFromJsonAsync<JsonElement>($"{Url}?studentId={student}&deviceCategory={category}");

        list.GetArrayLength().ShouldBe(1);
        list[0].GetProperty("id").GetGuid().ShouldBe(granted.GetProperty("id").GetGuid());
        list[0].GetProperty("active").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task An_expired_approval_is_not_active_and_hidden_by_default()
    {
        var student = Guid.NewGuid();
        var category = NewCategory();
        var granted = await GrantAsync(Guid.NewGuid(), student, category);

        // Let it expire. The CHECK (expires_on >= created_at::date) also applies to UPDATE,
        // so created_at moves back together with expires_on.
        await using (var scope = LabAppointmentFixture.App(api).Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
            var id = granted.GetProperty("id").GetGuid();
            var yesterday = Today.AddDays(-1);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE lab.lab_approvals SET created_at = now() - interval '30 days', expires_on = {yesterday} WHERE id = {id}");
        }

        var client = LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant);
        var activeOnly = await client.GetFromJsonAsync<JsonElement>($"{Url}?studentId={student}&deviceCategory={category}");
        activeOnly.GetArrayLength().ShouldBe(0);

        var all = await client.GetFromJsonAsync<JsonElement>($"{Url}?studentId={student}&deviceCategory={category}&activeOnly=false");
        all.GetArrayLength().ShouldBe(1);
        all[0].GetProperty("active").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_student_sees_only_own_approvals_even_with_another_studentId()
    {
        var student = Guid.NewGuid();
        var other = Guid.NewGuid();
        var category = NewCategory();
        await GrantAsync(Guid.NewGuid(), student, category);
        await GrantAsync(Guid.NewGuid(), other, category);

        var list = await LabAppointmentFixture.ClientAs(api, Roles.Student, student)
            .GetFromJsonAsync<JsonElement>($"{Url}?studentId={other}&deviceCategory={category}");

        list.GetArrayLength().ShouldBe(1);
        list[0].GetProperty("studentId").GetGuid().ShouldBe(student);
    }

    [Fact]
    public async Task An_instructor_sees_only_the_approvals_they_granted()
    {
        var instructor = Guid.NewGuid();
        var category = NewCategory();
        await GrantAsync(instructor, Guid.NewGuid(), category);
        await GrantAsync(Guid.NewGuid(), Guid.NewGuid(), category);

        var list = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor)
            .GetFromJsonAsync<JsonElement>($"{Url}?deviceCategory={category}");

        list.GetArrayLength().ShouldBe(1);
        list[0].GetProperty("instructorId").GetGuid().ShouldBe(instructor);
    }

    [Fact]
    public async Task A_secretary_cannot_list_403()
    {
        var response = await LabAppointmentFixture.ClientAs(api, Roles.Secretary).GetAsync(Url);
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    // ---- US-06 uses the approval ----------------------------------------------------------------------

    [Fact]
    public async Task The_granted_approval_satisfies_the_lab_reservation_check_of_US_06()
    {
        var student = Guid.NewGuid();
        var category = NewCategory();
        await GrantAsync(Guid.NewGuid(), student, category);

        // A resource of that category; no training yet → US-06 now stops at TRAINING_REQUIRED, not LAB_APPROVAL_REQUIRED.
        var resource = await LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant).PostAsJsonAsync("/api/v1/resources",
            new { name = "Scope", type = "DEVICE", category, location = "B-204" });
        resource.StatusCode.ShouldBe(HttpStatusCode.Created);
        var resourceId = (await JsonOf(resource)).GetProperty("id").GetGuid();

        var startsAt = DateTimeOffset.UtcNow.AddDays(3);
        var reservation = await LabAppointmentFixture.ClientAs(api, Roles.Student, student).PostAsJsonAsync("/api/v1/reservations",
            new { resourceId, startsAt, endsAt = startsAt.AddHours(1) });

        await ShouldBeProblem(reservation, HttpStatusCode.Forbidden, "TRAINING_REQUIRED");
    }
}
