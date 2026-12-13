using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.Lab.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Bookademic.Tests.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Lab;

/// <summary>US-13 (#17): grant a lab approval from an office-hour appointment, and list approvals by role.</summary>
public class LabApprovalServiceTests
{
    // 10:00 in Istanbul on 10 March 2030.
    private static readonly DateTimeOffset Now = new(2030, 3, 10, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2030, 3, 10);

    private readonly LabDbContext _db = TestDb.Create<LabDbContext>(o => new LabDbContext(o));
    private readonly StubAppointmentLookup _appointments = new();
    private readonly InMemoryBookingEngine _booking = new();
    private readonly Guid _instructor = Guid.NewGuid();
    private readonly Guid _student = Guid.NewGuid();

    private LabApprovalService Service() => new(_db, _appointments, _booking, new FakeTimeProvider(Now));

    private Guid Appointment(ReservationStatus status, ScheduleType type = ScheduleType.OFFICE_HOUR, Guid? host = null)
    {
        var info = _appointments.Add(host ?? _instructor, _student, type, null, Now.AddHours(-2));
        _booking.Add(info.Id, Guid.NewGuid(), _student, status, info.StartsAt);
        return info.Id;
    }

    private static NewLabApproval Request(Guid appointmentId, DateOnly? expiresOn = null) =>
        new() { AppointmentId = appointmentId, DeviceCategory = "Oscilloscope", ExpiresOn = expiresOn ?? Today.AddDays(30) };

    [Fact]
    public async Task Grant_stores_the_approval_for_the_student_of_the_appointment()
    {
        var appointmentId = Appointment(ReservationStatus.COMPLETED);

        var dto = await Service().GrantAsync(Request(appointmentId), _instructor, default);

        dto.StudentId.ShouldBe(_student);
        dto.InstructorId.ShouldBe(_instructor);
        dto.AppointmentId.ShouldBe(appointmentId);
        dto.DeviceCategory.ShouldBe("Oscilloscope");
        dto.ExpiresOn.ShouldBe(Today.AddDays(30));
        dto.Active.ShouldBeTrue();
        (await _db.LabApprovals.AsNoTracking().SingleAsync()).Id.ShouldBe(dto.Id);
    }

    [Fact]
    public async Task Grant_with_an_end_date_in_the_past_is_400_before_the_appointment_is_read()
    {
        var ex = await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(Request(Guid.NewGuid(), Today.AddDays(-1)), _instructor, default));

        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task Grant_for_an_unknown_appointment_is_404()
    {
        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(Request(Guid.NewGuid()), _instructor, default))).Status.ShouldBe(404);
    }

    [Fact]
    public async Task Grant_when_M2_has_no_reservation_is_404()
    {
        var info = _appointments.Add(_instructor, _student, ScheduleType.OFFICE_HOUR, null, Now);

        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(Request(info.Id), _instructor, default))).Status.ShouldBe(404);
    }

    [Fact]
    public async Task Grant_from_another_instructors_appointment_is_403_and_stores_nothing()
    {
        var appointmentId = Appointment(ReservationStatus.APPROVED, host: Guid.NewGuid());

        (await Should.ThrowAsync<DomainException>(() =>
            Service().GrantAsync(Request(appointmentId), _instructor, default))).Status.ShouldBe(403);
        (await _db.LabApprovals.CountAsync()).ShouldBe(0);
    }

    private async Task<(LabApproval Mine, LabApproval Expired, LabApproval OtherInstructor, LabApproval OtherStudent)> SeedList()
    {
        var otherStudent = Guid.NewGuid();
        var mine = new LabApproval(Guid.NewGuid(), _student, _instructor, Guid.NewGuid(), "Oscilloscope", Today.AddDays(10));
        var expired = new LabApproval(Guid.NewGuid(), _student, _instructor, Guid.NewGuid(), "Oscilloscope", Today.AddDays(-1));
        var otherInstructor = new LabApproval(Guid.NewGuid(), _student, Guid.NewGuid(), Guid.NewGuid(), "3D printer", Today.AddDays(20));
        var otherStudentRow = new LabApproval(Guid.NewGuid(), otherStudent, _instructor, Guid.NewGuid(), "Oscilloscope", Today);
        _db.LabApprovals.AddRange(mine, expired, otherInstructor, otherStudentRow);
        await _db.SaveChangesAsync();
        return (mine, expired, otherInstructor, otherStudentRow);
    }

    [Fact]
    public async Task A_research_assistant_sees_every_approval_ordered_by_end_date()
    {
        var (mine, expired, otherInstructor, otherStudent) = await SeedList();

        var rows = await Service().ListAsync(Guid.NewGuid(), Roles.ResearchAssistant, null, null, false, default);

        rows.Select(r => r.Id).ShouldBe([expired.Id, otherStudent.Id, mine.Id, otherInstructor.Id]);
        rows[0].Active.ShouldBeFalse();
        rows[1].Active.ShouldBeTrue(); // ends today
    }

    [Fact]
    public async Task An_instructor_sees_only_the_approvals_they_granted()
    {
        var (_, _, otherInstructor, _) = await SeedList();

        var rows = await Service().ListAsync(_instructor, Roles.Instructor, null, null, false, default);

        rows.Count.ShouldBe(3);
        rows.ShouldNotContain(r => r.Id == otherInstructor.Id);
    }

    [Fact]
    public async Task A_student_sees_only_their_own_and_the_studentId_parameter_is_ignored()
    {
        var (_, _, _, otherStudent) = await SeedList();

        var rows = await Service().ListAsync(_student, Roles.Student, otherStudent.StudentId, null, false, default);

        rows.Count.ShouldBe(3);
        rows.ShouldAllBe(r => r.StudentId == _student);
    }

    [Fact]
    public async Task StudentId_category_and_activeOnly_filters_combine()
    {
        var (mine, _, _, _) = await SeedList();

        var rows = await Service().ListAsync(Guid.NewGuid(), Roles.Admin, _student, " Oscilloscope ", true, default);

        rows.ShouldHaveSingleItem().Id.ShouldBe(mine.Id);
    }

    [Theory]
    [InlineData(Roles.Secretary)]
    [InlineData(null)]
    public async Task Other_roles_are_403(string? role) =>
        (await Should.ThrowAsync<DomainException>(() =>
            Service().ListAsync(Guid.NewGuid(), role, null, null, false, default))).Status.ShouldBe(403);
}
