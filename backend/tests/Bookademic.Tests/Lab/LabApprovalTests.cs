using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Lab;

/// <summary>US-13 (#17): grant rules without a database.</summary>
public class LabApprovalRulesTests
{
    private static readonly Guid Instructor = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void An_end_date_of_today_is_allowed() => Should.NotThrow(() => LabApprovalRules.EnsureNotExpired(Today, Today));

    [Fact]
    public void An_end_date_in_the_future_is_allowed() =>
        Should.NotThrow(() => LabApprovalRules.EnsureNotExpired(Today.AddMonths(3), Today));

    [Fact]
    public void An_end_date_in_the_past_is_400_VALIDATION_ERROR()
    {
        var e = Should.Throw<DomainException>(() => LabApprovalRules.EnsureNotExpired(Today.AddDays(-1), Today));
        e.Status.ShouldBe(400);
        e.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.COMPLETED)]
    public void Own_office_hour_appointment_that_is_approved_or_completed_is_allowed(ReservationStatus status) =>
        Should.NotThrow(() => LabApprovalRules.EnsureCanGrant(ScheduleType.OFFICE_HOUR, Instructor, status, Instructor));

    [Theory]
    [InlineData(ScheduleType.SUPPORT)]
    [InlineData(ScheduleType.TRAINING)]
    public void Another_schedule_type_is_403(ScheduleType type) =>
        ShouldBeForbidden(() => LabApprovalRules.EnsureCanGrant(type, Instructor, ReservationStatus.APPROVED, Instructor));

    [Fact]
    public void An_appointment_of_another_instructor_is_403() =>
        ShouldBeForbidden(() => LabApprovalRules.EnsureCanGrant(
            ScheduleType.OFFICE_HOUR, Guid.NewGuid(), ReservationStatus.APPROVED, Instructor));

    [Theory]
    [InlineData(ReservationStatus.PENDING)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    public void An_appointment_that_did_not_take_place_is_403(ReservationStatus status) =>
        ShouldBeForbidden(() => LabApprovalRules.EnsureCanGrant(ScheduleType.OFFICE_HOUR, Instructor, status, Instructor));

    private static void ShouldBeForbidden(Action act)
    {
        var e = Should.Throw<DomainException>(act);
        e.Status.ShouldBe(403);
        e.Code.ShouldBe(ErrorCodes.Forbidden);
    }
}

/// <summary>US-13 (#17): the request body and the computed "active" flag.</summary>
public class LabApprovalModelTests
{
    private static List<string> InvalidMembers(NewLabApproval request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results.SelectMany(r => r.MemberNames).ToList();
    }

    private static NewLabApproval Valid(Guid? appointmentId = null, string? category = "Oscilloscope", DateOnly? expiresOn = null) =>
        new() { AppointmentId = appointmentId ?? Guid.NewGuid(), DeviceCategory = category, ExpiresOn = expiresOn ?? new DateOnly(2027, 1, 31) };

    [Fact]
    public void A_complete_request_is_valid() => InvalidMembers(Valid()).ShouldBeEmpty();

    [Fact]
    public void Appointment_is_required() =>
        InvalidMembers(new NewLabApproval { DeviceCategory = "Oscilloscope", ExpiresOn = new DateOnly(2027, 1, 31) })
            .ShouldContain("AppointmentId");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Device_category_is_required(string? category) =>
        InvalidMembers(Valid(category: category)).ShouldContain("DeviceCategory");

    [Fact]
    public void Device_category_is_at_most_60_characters() =>
        InvalidMembers(Valid(category: new string('x', 61))).ShouldContain("DeviceCategory");

    [Fact]
    public void End_date_is_required() =>
        InvalidMembers(new NewLabApproval { AppointmentId = Guid.NewGuid(), DeviceCategory = "Oscilloscope" })
            .ShouldContain("ExpiresOn");

    [Fact]
    public void Approval_is_active_until_the_end_of_its_expiry_day()
    {
        var approval = new LabApproval(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), " Oscilloscope ",
            new DateOnly(2026, 12, 31));

        approval.DeviceCategory.ShouldBe("Oscilloscope");
        LabApprovalDto.From(approval, new DateOnly(2026, 12, 31)).Active.ShouldBeTrue();
        LabApprovalDto.From(approval, new DateOnly(2027, 1, 1)).Active.ShouldBeFalse();
    }
}
