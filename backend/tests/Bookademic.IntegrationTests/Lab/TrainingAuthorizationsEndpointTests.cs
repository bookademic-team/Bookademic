using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Contracts;
using Bookademic.Lab.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-14 (#18): POST and GET /training-authorizations against a real PostgreSQL. Every acceptance criterion has a test (DoD):
/// only a TRAINING appointment (else 400 NOT_A_TRAINING_APPOINTMENT) and it becomes COMPLETED; per category and valid until
/// the configured semester end; a second one for the same category → 409 TRAINING_ALREADY_GRANTED; the approving instructor
/// is notified (TrainingGranted carries the recipients for US-04).
/// </summary>
[Collection(ApiCollection.Name)]
public class TrainingAuthorizationsEndpointTests(ApiFactory api)
{
    private const string Url = "/api/v1/training-authorizations";

    private static string NewCategory() => "Cat-" + Guid.NewGuid().ToString("N")[..10];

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

    /// <summary>A training that has already started (a random time in the last days), so it can be recorded.</summary>
    private static DateTimeOffset Past() => DateTimeOffset.UtcNow.AddHours(-1).AddMinutes(-Random.Shared.Next(0, 500_000));

    private Task<AppointmentInfo> Training(Guid assistant, Guid student, string category,
        ReservationStatus status = ReservationStatus.APPROVED, DateTimeOffset? startsAt = null) =>
        LabAppointmentFixture.CreateAppointmentAsync(api, assistant, student, ScheduleType.TRAINING, status, category,
            startsAt ?? Past());

    private Task<HttpResponseMessage> Record(Guid assistant, Guid appointmentId) =>
        LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant, assistant).PostAsJsonAsync(Url, new { appointmentId });

    private async Task<ReservationStatus> StatusOf(Guid appointmentId)
    {
        await using var scope = LabAppointmentFixture.App(api).Services.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        return (await engine.GetAsync(appointmentId))!.Status;
    }

    // ---- POST /training-authorizations ------------------------------------------------------------------

    [Fact]
    public async Task Research_assistant_records_a_training_201_and_the_appointment_becomes_COMPLETED()
    {
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var category = NewCategory();
        var appointment = await Training(assistant, student, category);

        var response = await Record(assistant, appointment.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await JsonOf(response);
        body.GetProperty("studentId").GetGuid().ShouldBe(student);
        body.GetProperty("deviceCategory").GetString().ShouldBe(category);     // the training's category
        body.GetProperty("grantedBy").GetGuid().ShouldBe(assistant);
        body.GetProperty("appointmentId").GetGuid().ShouldBe(appointment.Id);
        body.GetProperty("validUntil").GetString().ShouldBe(SemesterEndToday().ToString("yyyy-MM-dd"));

        (await StatusOf(appointment.Id)).ShouldBe(ReservationStatus.COMPLETED);
    }

    [Fact]
    public async Task An_already_completed_training_can_be_recorded()
    {
        var assistant = Guid.NewGuid();
        var appointment = await Training(assistant, Guid.NewGuid(), NewCategory(), ReservationStatus.COMPLETED);

        var response = await Record(assistant, appointment.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await StatusOf(appointment.Id)).ShouldBe(ReservationStatus.COMPLETED);
    }

    [Theory]
    [InlineData(ScheduleType.OFFICE_HOUR)]
    [InlineData(ScheduleType.SUPPORT)]
    public async Task An_appointment_that_is_not_a_training_is_400_and_stays_unchanged(ScheduleType type)
    {
        var assistant = Guid.NewGuid();
        var appointment = await LabAppointmentFixture.CreateAppointmentAsync(api, assistant, Guid.NewGuid(), type,
            ReservationStatus.APPROVED, startsAt: Past());

        var response = await Record(assistant, appointment.Id);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "NOT_A_TRAINING_APPOINTMENT");
        (await StatusOf(appointment.Id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task A_second_authorization_for_the_same_category_is_409_TRAINING_ALREADY_GRANTED()
    {
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var category = NewCategory();
        (await Record(assistant, (await Training(assistant, student, category)).Id)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var second = await Training(assistant, student, category);
        var response = await Record(assistant, second.Id);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "TRAINING_ALREADY_GRANTED");
        (await StatusOf(second.Id)).ShouldBe(ReservationStatus.APPROVED);   // nothing was completed
    }

    [Fact]
    public async Task The_same_student_can_be_authorized_for_another_category()
    {
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        (await Record(assistant, (await Training(assistant, student, NewCategory())).Id)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var response = await Record(assistant, (await Training(assistant, student, NewCategory())).Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Two_requests_for_the_same_student_and_category_at_once_create_one_authorization()
    {
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var category = NewCategory();
        var first = await Training(assistant, student, category);
        var second = await Training(assistant, student, category);

        var responses = await Task.WhenAll(Record(assistant, first.Id), Record(assistant, second.Id));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
    }

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.CANCELLED)]
    public async Task A_training_that_did_not_take_place_is_409(ReservationStatus status)
    {
        var assistant = Guid.NewGuid();
        var appointment = await Training(assistant, Guid.NewGuid(), NewCategory(), status);

        var response = await Record(assistant, appointment.Id);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task A_training_that_has_not_started_yet_is_409_and_stays_APPROVED()
    {
        var assistant = Guid.NewGuid();
        var nextWeek = await Training(assistant, Guid.NewGuid(), NewCategory(), startsAt: DateTimeOffset.UtcNow.AddDays(7));

        var response = await Record(assistant, nextWeek.Id);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "INVALID_STATE_TRANSITION");
        (await StatusOf(nextWeek.Id)).ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task A_training_of_another_research_assistant_is_403()
    {
        var appointment = await Training(Guid.NewGuid(), Guid.NewGuid(), NewCategory());

        var response = await Record(Guid.NewGuid(), appointment.Id);

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task An_unknown_appointment_is_404()
    {
        var response = await Record(Guid.NewGuid(), Guid.NewGuid());
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_missing_appointment_id_is_400_VALIDATION_ERROR()
    {
        var response = await LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant).PostAsJsonAsync(Url, new { });
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Theory]
    [InlineData(Roles.Student)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]       // OpenAPI and FR-M3-07: only RESEARCH_ASSISTANT records a training
    public async Task Other_roles_cannot_record_403(string role)
    {
        var response = await LabAppointmentFixture.ClientAs(api, role).PostAsJsonAsync(Url, new { appointmentId = Guid.NewGuid() });
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        var response = await LabAppointmentFixture.Anonymous(api).PostAsJsonAsync(Url, new { appointmentId = Guid.NewGuid() });
        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    // ---- notification for US-04 ---------------------------------------------------------------------------

    [Fact]
    public async Task The_approving_instructor_is_in_the_TrainingGranted_event()
    {
        var instructor = Guid.NewGuid();
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var category = NewCategory();

        // US-13: the instructor approves the student for the category after an office-hour meeting.
        var meeting = await LabAppointmentFixture.CreateAppointmentAsync(api, instructor, student, ScheduleType.OFFICE_HOUR,
            ReservationStatus.COMPLETED);
        var approval = await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor).PostAsJsonAsync("/api/v1/lab-approvals",
            new
            {
                appointmentId = meeting.Id,
                deviceCategory = category,
                expiresOn = Istanbul.DateOf(DateTimeOffset.UtcNow).AddMonths(2).ToString("yyyy-MM-dd")
            });
        approval.StatusCode.ShouldBe(HttpStatusCode.Created);

        var recorder = LabAppointmentFixture.App(api).Services.GetRequiredService<TrainingGrantedRecorder>();
        var response = await Record(assistant, (await Training(assistant, student, category)).Id);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        var granted = recorder.Events.Single(e => e.StudentId == student && e.DeviceCategory == category);
        granted.ApprovingInstructorIds.Single().ShouldBe(instructor);
        granted.GrantedBy.ShouldBe(assistant);
    }

    // ---- GET /training-authorizations ---------------------------------------------------------------------

    [Fact]
    public async Task Staff_see_the_authorization_and_a_student_only_their_own()
    {
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var other = Guid.NewGuid();
        var category = NewCategory();
        (await Record(assistant, (await Training(assistant, student, category)).Id)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Record(assistant, (await Training(assistant, other, category)).Id)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var forAssistant = await LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant)
            .GetFromJsonAsync<JsonElement>($"{Url}?deviceCategory={category}");
        forAssistant.GetArrayLength().ShouldBe(2);

        var forInstructor = await LabAppointmentFixture.ClientAs(api, Roles.Instructor)
            .GetFromJsonAsync<JsonElement>($"{Url}?studentId={student}&deviceCategory={category}");
        forInstructor.GetArrayLength().ShouldBe(1);

        var forStudent = await LabAppointmentFixture.ClientAs(api, Roles.Student, student)
            .GetFromJsonAsync<JsonElement>($"{Url}?studentId={other}&deviceCategory={category}");
        forStudent.GetArrayLength().ShouldBe(1);
        forStudent[0].GetProperty("studentId").GetGuid().ShouldBe(student);
    }

    [Fact]
    public async Task A_secretary_cannot_list_403()
    {
        var response = await LabAppointmentFixture.ClientAs(api, Roles.Secretary).GetAsync(Url);
        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    // ---- US-06 uses the authorization ----------------------------------------------------------------------

    [Fact]
    public async Task With_approval_and_training_the_student_can_request_a_lab_reservation()
    {
        var instructor = Guid.NewGuid();
        var assistant = Guid.NewGuid();
        var student = Guid.NewGuid();
        var category = NewCategory();

        var meeting = await LabAppointmentFixture.CreateAppointmentAsync(api, instructor, student, ScheduleType.OFFICE_HOUR,
            ReservationStatus.APPROVED);
        (await LabAppointmentFixture.ClientAs(api, Roles.Instructor, instructor).PostAsJsonAsync("/api/v1/lab-approvals",
            new
            {
                appointmentId = meeting.Id,
                deviceCategory = category,
                expiresOn = Istanbul.DateOf(DateTimeOffset.UtcNow).AddMonths(2).ToString("yyyy-MM-dd")
            }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Record(assistant, (await Training(assistant, student, category)).Id)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var resource = await LabAppointmentFixture.ClientAs(api, Roles.ResearchAssistant).PostAsJsonAsync("/api/v1/resources",
            new { name = "Scope", type = "DEVICE", category, location = "B-204" });
        var resourceId = (await JsonOf(resource)).GetProperty("id").GetGuid();

        var startsAt = DateTimeOffset.UtcNow.AddDays(4);
        var reservation = await LabAppointmentFixture.ClientAs(api, Roles.Student, student).PostAsJsonAsync("/api/v1/reservations",
            new { resourceId, startsAt, endsAt = startsAt.AddHours(1) });

        reservation.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await JsonOf(reservation)).GetProperty("status").GetString().ShouldBe("PENDING");
    }

    private DateOnly SemesterEndToday()
    {
        var configuration = LabAppointmentFixture.App(api).Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        return SemesterEnd.For(Istanbul.DateOf(DateTimeOffset.UtcNow), configuration[TrainingService.SemesterEndKey]);
    }
}

/// <summary>Collects TrainingGranted events of the test host (a singleton, registered in <see cref="LabAppointmentFixture"/>).</summary>
public sealed class TrainingGrantedRecorder : IEventHandler<TrainingGranted>
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<TrainingGranted> _events = new();

    public IReadOnlyCollection<TrainingGranted> Events => _events;

    public Task HandleAsync(TrainingGranted e, CancellationToken ct)
    {
        _events.Enqueue(e);
        return Task.CompletedTask;
    }
}
