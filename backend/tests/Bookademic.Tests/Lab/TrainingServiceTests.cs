using Bookademic.Booking.Contracts;
using Bookademic.Lab.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.Lab.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Bookademic.Tests.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Lab;

/// <summary>
/// US-14 (#18): a research assistant records a completed training; the appointment becomes COMPLETED,
/// the authorization is stored and TrainingGranted names the instructors who approved the student.
/// </summary>
public class TrainingServiceTests
{
    private static readonly DateTimeOffset Now = new(2030, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2030, 3, 10);

    private readonly LabDbContext _db = TestDb.Create<LabDbContext>(o => new LabDbContext(o));
    private readonly StubAppointmentLookup _appointments = new();
    private readonly InMemoryBookingEngine _booking = new();
    private readonly ImmediateUnitOfWork _unitOfWork = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly Guid _assistant = Guid.NewGuid();
    private readonly Guid _student = Guid.NewGuid();

    private TrainingService Service(string? semesterEnd = "2030-06-15") =>
        new(_db, _appointments, _booking, _unitOfWork, _events,
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [TrainingService.SemesterEndKey] = semesterEnd })
                .Build(),
            new FakeTimeProvider(Now));

    private Guid Training(ReservationStatus status, int startedHoursAgo = 2, string? category = " Oscilloscope ",
        ScheduleType type = ScheduleType.TRAINING)
    {
        var info = _appointments.Add(_assistant, _student, type, category, Now.AddHours(-startedHoursAgo));
        _booking.Add(info.Id, Guid.NewGuid(), _student, status, info.StartsAt);
        return info.Id;
    }

    [Fact]
    public async Task Grant_completes_the_training_stores_the_authorization_and_notifies_the_approvers()
    {
        var approver = Guid.NewGuid();
        _db.LabApprovals.AddRange(
            new LabApproval(Guid.NewGuid(), _student, approver, Guid.NewGuid(), "Oscilloscope", Today.AddDays(5)),
            new LabApproval(Guid.NewGuid(), _student, approver, Guid.NewGuid(), "Oscilloscope", Today.AddDays(9)),
            new LabApproval(Guid.NewGuid(), _student, Guid.NewGuid(), Guid.NewGuid(), "Oscilloscope", Today.AddDays(-1)),
            new LabApproval(Guid.NewGuid(), _student, Guid.NewGuid(), Guid.NewGuid(), "3D printer", Today.AddDays(5)));
        await _db.SaveChangesAsync();
        var appointmentId = Training(ReservationStatus.APPROVED);

        var dto = await Service().GrantAsync(appointmentId, _assistant, default);

        dto.StudentId.ShouldBe(_student);
        dto.DeviceCategory.ShouldBe("Oscilloscope");
        dto.GrantedBy.ShouldBe(_assistant);
        dto.AppointmentId.ShouldBe(appointmentId);
        dto.ValidUntil.ShouldBe(new DateOnly(2030, 6, 15));
        _booking.Completed.ShouldBe([appointmentId]);
        _unitOfWork.Calls.ShouldBe(1);
        (await _db.TrainingAuthorizations.AsNoTracking().SingleAsync()).Id.ShouldBe(dto.Id);

        var e = _events.Published.ShouldHaveSingleItem().ShouldBeOfType<TrainingGranted>();
        e.TrainingAuthorizationId.ShouldBe(dto.Id);
        e.ApprovingInstructorIds.ShouldBe([approver]);
        e.OccurredAt.ShouldBe(Now);
    }

    [Fact]
    public async Task An_already_completed_training_is_not_completed_again()
    {
        var appointmentId = Training(ReservationStatus.COMPLETED);

        await Service(semesterEnd: null).GrantAsync(appointmentId, _assistant, default);

        _booking.Completed.ShouldBeEmpty();
        (await _db.TrainingAuthorizations.AsNoTracking().SingleAsync()).ValidUntil.ShouldBe(new DateOnly(2030, 6, 30));
    }

    [Fact]
    public async Task A_second_authorization_for_the_same_category_is_409()
    {
        _db.TrainingAuthorizations.Add(new TrainingAuthorization(Guid.NewGuid(), _student, "Oscilloscope", _assistant,
            Guid.NewGuid(), Today.AddDays(60)));
        await _db.SaveChangesAsync();
        var appointmentId = Training(ReservationStatus.APPROVED);

        var ex = await Should.ThrowAsync<DomainException>(() => Service().GrantAsync(appointmentId, _assistant, default));

        ex.Code.ShouldBe(ErrorCodes.TrainingAlreadyGranted);
        _booking.Completed.ShouldBeEmpty();
        _events.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_appointment_or_reservation_is_404()
    {
        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(Guid.NewGuid(), _assistant, default))).Status.ShouldBe(404);

        var info = _appointments.Add(_assistant, _student, ScheduleType.TRAINING, "Oscilloscope", Now);
        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(info.Id, _assistant, default))).Status.ShouldBe(404);
    }

    [Fact]
    public async Task Another_hosts_training_is_403()
    {
        var appointmentId = Training(ReservationStatus.APPROVED);

        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(appointmentId, Guid.NewGuid(), default))).Status.ShouldBe(403);
    }

    [Fact]
    public async Task A_training_that_has_not_started_is_409()
    {
        var appointmentId = Training(ReservationStatus.APPROVED, startedHoursAgo: -24);

        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(appointmentId, _assistant, default))).Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    private async Task<(TrainingAuthorization Mine, TrainingAuthorization Other)> SeedList()
    {
        var mine = new TrainingAuthorization(Guid.NewGuid(), _student, "Oscilloscope", _assistant, Guid.NewGuid(), Today);
        var other = new TrainingAuthorization(Guid.NewGuid(), Guid.NewGuid(), "3D printer", _assistant, Guid.NewGuid(), Today);
        _db.TrainingAuthorizations.AddRange(mine, other);
        await _db.SaveChangesAsync();
        return (mine, other);
    }

    [Theory]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.Admin)]
    public async Task Staff_see_every_authorization(string role)
    {
        await SeedList();

        (await Service().ListAsync(Guid.NewGuid(), role, null, null, default)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Staff_can_filter_by_student_and_category()
    {
        var (mine, _) = await SeedList();

        (await Service().ListAsync(Guid.NewGuid(), Roles.Instructor, _student, null, default))
            .ShouldHaveSingleItem().Id.ShouldBe(mine.Id);
        (await Service().ListAsync(Guid.NewGuid(), Roles.Instructor, null, " 3D printer ", default))
            .ShouldHaveSingleItem().DeviceCategory.ShouldBe("3D printer");
    }

    [Fact]
    public async Task A_student_sees_only_their_own_whatever_studentId_says()
    {
        var (mine, other) = await SeedList();

        (await Service().ListAsync(_student, Roles.Student, other.StudentId, null, default))
            .ShouldHaveSingleItem().Id.ShouldBe(mine.Id);
    }

    [Fact]
    public async Task A_secretary_is_403() =>
        (await Should.ThrowAsync<DomainException>(() =>
            Service().ListAsync(Guid.NewGuid(), Roles.Secretary, null, null, default))).Status.ShouldBe(403);
}
