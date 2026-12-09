using System.ComponentModel.DataAnnotations;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Services;

namespace Bookademic.Tests.Lab;

/// <summary>US-11 (#15): rules of the Resource entity that need no database.</summary>
public class ResourceTests
{
    [Fact]
    public void A_new_resource_is_AVAILABLE()
    {
        var r = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204", "DS1ZA2219");

        r.Status.ShouldBe(ResourceStatus.AVAILABLE);
        r.MaintenanceReason.ShouldBeNull();
    }

    [Fact]
    public void Text_fields_are_trimmed()
    {
        var r = new Resource(Guid.NewGuid(), "  Rigol DS1054Z ", ResourceType.DEVICE, " Oscilloscope ", " B-204 ", " DS1ZA2219 ");

        r.Name.ShouldBe("Rigol DS1054Z");
        r.Category.ShouldBe("Oscilloscope");
        r.Location.ShouldBe("B-204");
        r.SerialNumber.ShouldBe("DS1ZA2219");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" DS1ZA2219 ", "DS1ZA2219")]
    public void A_blank_serial_number_means_no_serial_number(string? input, string? expected) =>
        Resource.NormalizeSerialNumber(input).ShouldBe(expected);

    [Fact]
    public void Update_changes_the_editable_fields_but_keeps_id_and_status()
    {
        var id = Guid.NewGuid();
        var r = new Resource(id, "Old name", ResourceType.DEVICE, "Oscilloscope", "B-204", "SN-1");

        r.Update("New name", ResourceType.ROOM, "Lab room", "B-205", null);

        r.Id.ShouldBe(id);
        r.Name.ShouldBe("New name");
        r.Type.ShouldBe(ResourceType.ROOM);
        r.Category.ShouldBe("Lab room");
        r.Location.ShouldBe("B-205");
        r.SerialNumber.ShouldBeNull();
        r.Status.ShouldBe(ResourceStatus.AVAILABLE);
    }

    [Fact]
    public void Dto_copies_every_field()
    {
        var r = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204", "DS1ZA2219");

        var dto = ResourceDto.From(r);

        dto.ShouldBe(new ResourceDto(r.Id, "Rigol DS1054Z", ResourceType.DEVICE, "Oscilloscope", "B-204",
            "DS1ZA2219", ResourceStatus.AVAILABLE));
    }
}

/// <summary>US-11 (#15): field rules of the request body (→ 400 VALIDATION_ERROR through [ApiController]).</summary>
public class ResourceRequestValidationTests
{
    private static ResourceRequest Valid(
        string? name = "Rigol DS1054Z", ResourceType? type = ResourceType.DEVICE, string? category = "Oscilloscope",
        string? location = "B-204", string? serialNumber = null) =>
        new() { Name = name, Type = type, Category = category, Location = location, SerialNumber = serialNumber };

    private static List<string> InvalidMembers(ResourceRequest request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results.SelectMany(r => r.MemberNames).ToList();
    }

    [Fact]
    public void A_complete_request_is_valid() => InvalidMembers(Valid()).ShouldBeEmpty();

    [Fact]
    public void Serial_number_is_optional() => InvalidMembers(Valid(serialNumber: null)).ShouldBeEmpty();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_is_required(string? name) => InvalidMembers(Valid(name: name)).ShouldContain("Name");

    [Fact]
    public void Name_is_at_most_120_characters()
    {
        InvalidMembers(Valid(name: new string('a', 120))).ShouldBeEmpty();
        InvalidMembers(Valid(name: new string('a', 121))).ShouldContain("Name");
    }

    [Fact]
    public void Type_is_required() => InvalidMembers(Valid(type: null)).ShouldContain("Type");

    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public void Type_must_be_DEVICE_or_ROOM(int undefined) =>
        InvalidMembers(Valid(type: (ResourceType)undefined)).ShouldContain("Type");

    [Theory]
    [InlineData(ResourceType.DEVICE)]
    [InlineData(ResourceType.ROOM)]
    public void Both_defined_types_are_valid(ResourceType type) => InvalidMembers(Valid(type: type)).ShouldBeEmpty();

    [Fact]
    public void Category_is_required() => InvalidMembers(Valid(category: null)).ShouldContain("Category");

    [Fact]
    public void Location_is_required() => InvalidMembers(Valid(location: "")).ShouldContain("Location");

    [Fact]
    public void Serial_number_is_at_most_60_characters() =>
        InvalidMembers(Valid(serialNumber: new string('x', 61))).ShouldContain("SerialNumber");
}
