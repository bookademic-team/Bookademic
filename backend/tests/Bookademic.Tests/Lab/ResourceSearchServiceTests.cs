using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.Lab.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.Tests.Fakes;

namespace Bookademic.Tests.Lab;

/// <summary>US-12 (#16): GET /resources filters (type, category, availability through M2).</summary>
public class ResourceSearchServiceTests
{
    private static readonly DateTimeOffset From = new(2030, 2, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly LabDbContext _db = TestDb.Create<LabDbContext>(o => new LabDbContext(o));
    private readonly InMemoryBookingEngine _booking = new();

    private ResourceSearchService Service() => new(_db, _booking);

    private Resource Add(string name, ResourceType type, string category)
    {
        var resource = new Resource(Guid.NewGuid(), name, type, category, "Lab", null);
        _db.Resources.Add(resource);
        return resource;
    }

    private async Task<(Resource Scope1, Resource Scope2, Resource Room)> Seed()
    {
        var scope2 = Add("Scope 2", ResourceType.DEVICE, "Oscilloscope");
        var room = Add("Room 101", ResourceType.ROOM, "Meeting room");
        var scope1 = Add("Scope 1", ResourceType.DEVICE, "Oscilloscope");
        await _db.SaveChangesAsync();
        return (scope1, scope2, room);
    }

    [Fact]
    public async Task Without_filters_every_resource_is_listed_by_type_category_and_name()
    {
        var (scope1, scope2, room) = await Seed();

        var rows = await Service().SearchAsync(new ResourceSearchFilter(), default);

        rows.Select(r => r.Id).ShouldBe([scope1.Id, scope2.Id, room.Id]);
    }

    [Fact]
    public async Task Type_and_category_filters_ignore_case_and_spaces()
    {
        var (scope1, scope2, _) = await Seed();

        var rows = await Service().SearchAsync(
            new ResourceSearchFilter { Type = ResourceType.DEVICE, Category = "  oscilloSCOPE " }, default);

        rows.Select(r => r.Id).ShouldBe([scope1.Id, scope2.Id]);
    }

    [Fact]
    public async Task Availability_removes_resources_that_M2_reports_busy()
    {
        var (scope1, scope2, room) = await Seed();
        _booking.BusyResources.Add(scope1.Id);

        var rows = await Service().SearchAsync(
            new ResourceSearchFilter { AvailableFrom = From, AvailableTo = From.AddHours(2) }, default);

        rows.Select(r => r.Id).ShouldBe([scope2.Id, room.Id]);
    }

    [Fact]
    public async Task No_match_is_an_empty_list()
    {
        await Seed();

        var rows = await Service().SearchAsync(new ResourceSearchFilter { Category = "Microscope" }, default);

        rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Availability_on_an_empty_catalogue_does_not_ask_M2()
    {
        var rows = await Service().SearchAsync(
            new ResourceSearchFilter { AvailableFrom = From, AvailableTo = From.AddHours(1) }, default);

        rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Half_an_interval_is_400() =>
        (await Should.ThrowAsync<DomainException>(() =>
            Service().SearchAsync(new ResourceSearchFilter { AvailableFrom = From }, default))).Code.ShouldBe(ErrorCodes.ValidationError);
}
