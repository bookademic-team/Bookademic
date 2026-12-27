using Bookademic.Lab.Domain;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Lab;

/// <summary>US-16 (#20), FR-M3-11: maintenance rules of the Resource entity that need no database.</summary>
public class ResourceMaintenanceTests
{
    private static Resource NewDevice() =>
        new(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204", "DS1ZA2219");

    [Fact]
    public void Start_sets_MAINTENANCE_and_the_trimmed_reason()
    {
        var r = NewDevice();

        r.StartMaintenance("  Calibration of the probe  ");

        r.Status.ShouldBe(ResourceStatus.MAINTENANCE);
        r.MaintenanceReason.ShouldBe("Calibration of the probe");
    }

    [Fact]
    public void Start_twice_is_409_RESOURCE_IN_MAINTENANCE_and_keeps_the_first_reason()
    {
        var r = NewDevice();
        r.StartMaintenance("Calibration of the probe");

        var ex = Should.Throw<DomainException>(() => r.StartMaintenance("Another reason"));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.ResourceInMaintenance);
        r.MaintenanceReason.ShouldBe("Calibration of the probe");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("abcd")]
    [InlineData("  abcd  ")]
    public void A_reason_shorter_than_5_characters_is_400_and_nothing_changes(string? reason)
    {
        var r = NewDevice();

        var ex = Should.Throw<DomainException>(() => r.StartMaintenance(reason));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
        r.Status.ShouldBe(ResourceStatus.AVAILABLE);
        r.MaintenanceReason.ShouldBeNull();
    }

    [Fact]
    public void A_reason_longer_than_500_characters_is_400()
    {
        var ex = Should.Throw<DomainException>(() => NewDevice().StartMaintenance(new string('x', 501)));

        ex.Status.ShouldBe(400);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(500)]
    public void Reasons_of_5_and_500_characters_are_accepted(int length)
    {
        var r = NewDevice();

        r.StartMaintenance(new string('x', length));

        r.Status.ShouldBe(ResourceStatus.MAINTENANCE);
    }

    [Fact]
    public void A_bad_reason_is_400_even_when_already_in_maintenance()
    {
        // The body is checked first, so the same bad request always gets the same answer.
        var r = NewDevice();
        r.StartMaintenance("Calibration of the probe");

        Should.Throw<DomainException>(() => r.StartMaintenance("abc")).Status.ShouldBe(400);
    }

    [Fact]
    public void End_sets_AVAILABLE_and_clears_the_reason()
    {
        var r = NewDevice();
        r.StartMaintenance("Calibration of the probe");

        r.EndMaintenance();

        r.Status.ShouldBe(ResourceStatus.AVAILABLE);
        r.MaintenanceReason.ShouldBeNull();
    }

    [Fact]
    public void End_on_an_available_resource_changes_nothing()
    {
        var r = NewDevice();

        r.EndMaintenance();

        r.Status.ShouldBe(ResourceStatus.AVAILABLE);
        r.MaintenanceReason.ShouldBeNull();
    }

    [Fact]
    public void Update_does_not_end_maintenance()
    {
        var r = NewDevice();
        r.StartMaintenance("Calibration of the probe");

        r.Update("Renamed", ResourceType.DEVICE, "Oscilloscope", "B-204", null);

        r.Status.ShouldBe(ResourceStatus.MAINTENANCE);
        r.MaintenanceReason.ShouldBe("Calibration of the probe");
    }
}
