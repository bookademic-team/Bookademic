using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.Lab.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.Tests.Fakes;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Tests.Lab;

/// <summary>US-11 (#15): create, read and edit resources; serial numbers must be unique (409 DUPLICATE_SERIAL_NUMBER).</summary>
public class ResourceServiceTests
{
    private readonly LabDbContext _db = TestDb.Create<LabDbContext>(o => new LabDbContext(o));

    private ResourceService Service() => new(_db);

    private static ResourceRequest Request(string? serialNumber = "SN-100", string name = "Oscilloscope 1",
        ResourceType type = ResourceType.DEVICE) =>
        new() { Name = name, Type = type, Category = "Oscilloscope", Location = "Lab B-204", SerialNumber = serialNumber };

    [Fact]
    public async Task Create_stores_an_AVAILABLE_resource_and_returns_it()
    {
        var dto = await Service().CreateAsync(Request(" SN-100 "), default);

        dto.Name.ShouldBe("Oscilloscope 1");
        dto.SerialNumber.ShouldBe("SN-100");
        dto.Status.ShouldBe(ResourceStatus.AVAILABLE);
        (await _db.Resources.AsNoTracking().SingleAsync()).Id.ShouldBe(dto.Id);
    }

    [Fact]
    public async Task Create_with_a_serial_number_in_use_is_409()
    {
        await Service().CreateAsync(Request("SN-100"), default);

        var ex = await Should.ThrowAsync<DomainException>(() => Service().CreateAsync(Request("  SN-100"), default));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.DuplicateSerialNumber);
        (await _db.Resources.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Resources_without_a_serial_number_never_clash()
    {
        await Service().CreateAsync(Request(null, "Room A", ResourceType.ROOM), default);
        await Service().CreateAsync(Request("   ", "Room B", ResourceType.ROOM), default);

        (await _db.Resources.CountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Get_returns_the_resource_or_404()
    {
        var created = await Service().CreateAsync(Request(), default);

        (await Service().GetAsync(created.Id, default)).ShouldBe(created);
        (await Should.ThrowAsync<DomainException>(() => Service().GetAsync(Guid.NewGuid(), default))).Status.ShouldBe(404);
    }

    [Fact]
    public async Task Update_may_keep_its_own_serial_number()
    {
        var created = await Service().CreateAsync(Request("SN-100"), default);

        var updated = await Service().UpdateAsync(created.Id, Request("SN-100", "Oscilloscope (renamed)"), default);

        updated.Id.ShouldBe(created.Id);
        updated.Name.ShouldBe("Oscilloscope (renamed)");
        (await _db.Resources.AsNoTracking().SingleAsync()).Name.ShouldBe("Oscilloscope (renamed)");
    }

    [Fact]
    public async Task Update_to_another_resources_serial_number_is_409()
    {
        await Service().CreateAsync(Request("SN-100"), default);
        var second = await Service().CreateAsync(Request("SN-200", "Oscilloscope 2"), default);

        var ex = await Should.ThrowAsync<DomainException>(() => Service().UpdateAsync(second.Id, Request("SN-100"), default));

        ex.Code.ShouldBe(ErrorCodes.DuplicateSerialNumber);
    }

    [Fact]
    public async Task Update_of_an_unknown_resource_is_404() =>
        (await Should.ThrowAsync<DomainException>(() => Service().UpdateAsync(Guid.NewGuid(), Request(), default)))
            .Status.ShouldBe(404);
}
