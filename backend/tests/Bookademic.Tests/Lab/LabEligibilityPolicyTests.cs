using Bookademic.Lab.Domain;
using Bookademic.Lab.Eligibility;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Lab;

/// <summary>US-06 (#10): every branch of the lab eligibility decision, in the order of sequence/US-06.md.</summary>
public class LabEligibilityPolicyTests
{
    [Fact]
    public void Eligible_student_is_allowed() =>
        LabEligibilityPolicy.Decide(true, ResourceStatus.AVAILABLE, hasActiveApproval: true, hasValidTraining: true)
            .Allowed.ShouldBeTrue();

    [Fact]
    public void Missing_resource_is_404_before_anything_else()
    {
        var r = LabEligibilityPolicy.Decide(false, ResourceStatus.AVAILABLE, false, false);
        r.Allowed.ShouldBeFalse();
        r.Status.ShouldBe(404);
        r.ErrorCode.ShouldBe(ErrorCodes.NotFound);
    }

    [Fact]
    public void Maintenance_is_409_even_for_an_eligible_student()
    {
        var r = LabEligibilityPolicy.Decide(true, ResourceStatus.MAINTENANCE, true, true);
        r.Status.ShouldBe(409);
        r.ErrorCode.ShouldBe(ErrorCodes.ResourceInMaintenance);
    }

    [Fact]
    public void No_approval_is_403_LAB_APPROVAL_REQUIRED_before_training_is_checked()
    {
        var r = LabEligibilityPolicy.Decide(true, ResourceStatus.AVAILABLE, hasActiveApproval: false, hasValidTraining: false);
        r.Status.ShouldBe(403);
        r.ErrorCode.ShouldBe(ErrorCodes.LabApprovalRequired);
    }

    [Fact]
    public void Approval_without_training_is_403_TRAINING_REQUIRED()
    {
        var r = LabEligibilityPolicy.Decide(true, ResourceStatus.AVAILABLE, hasActiveApproval: true, hasValidTraining: false);
        r.Status.ShouldBe(403);
        r.ErrorCode.ShouldBe(ErrorCodes.TrainingRequired);
    }

    [Theory]
    // end instant (UTC)          → last day in Istanbul (UTC+3)
    [InlineData("2030-01-10T08:00:00Z", "2030-01-10")]   // 11:00 Istanbul
    [InlineData("2030-01-10T21:00:00Z", "2030-01-10")]   // ends exactly at 00:00 Istanbul → still the day before
    [InlineData("2030-01-10T21:30:00Z", "2030-01-11")]   // 00:30 Istanbul → the next day
    public void Eligibility_is_checked_on_the_last_day_of_the_reservation(string endsAt, string expected) =>
        LabEligibilityPolicy.LastDayOf(DateTimeOffset.Parse(endsAt, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Approval_is_active_on_its_expiry_day_and_not_after()
    {
        var a = new LabApproval(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), " Oscilloscope ", new DateOnly(2030, 1, 31));

        a.DeviceCategory.ShouldBe("Oscilloscope");
        a.IsActiveOn(new DateOnly(2030, 1, 31)).ShouldBeTrue();
        a.IsActiveOn(new DateOnly(2030, 2, 1)).ShouldBeFalse();
    }

    [Fact]
    public void Training_is_valid_until_its_last_day()
    {
        var t = new TrainingAuthorization(Guid.NewGuid(), Guid.NewGuid(), "Oscilloscope", Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2030, 1, 31));

        t.IsValidOn(new DateOnly(2030, 1, 31)).ShouldBeTrue();
        t.IsValidOn(new DateOnly(2030, 2, 1)).ShouldBeFalse();
    }
}
