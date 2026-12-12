using System.ComponentModel.DataAnnotations;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Services;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Lab;

/// <summary>
/// US-12 (#16): the rules of the catalogue search that need no database.
/// The filters themselves are tested against PostgreSQL in IntegrationTests/Lab/ResourceSearchEndpointTests.
/// </summary>
public class ResourceSearchTests
{
    private static readonly DateTimeOffset From = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    // ---- availability interval -------------------------------------------------------------------------

    [Fact]
    public void Without_an_interval_availability_is_not_filtered() =>
        ResourceSearchService.AvailabilityInterval(null, null).ShouldBeNull();

    [Fact]
    public void A_valid_interval_is_returned_as_given()
    {
        var interval = ResourceSearchService.AvailabilityInterval(From, From.AddHours(2));

        interval.ShouldNotBeNull();
        interval.Value.From.ShouldBe(From);
        interval.Value.To.ShouldBe(From.AddHours(2));
    }

    [Fact]
    public void Only_availableFrom_is_400_VALIDATION_ERROR()
    {
        var ex = Should.Throw<DomainException>(() => ResourceSearchService.AvailabilityInterval(From, null));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void Only_availableTo_is_400_VALIDATION_ERROR() =>
        Should.Throw<DomainException>(() => ResourceSearchService.AvailabilityInterval(null, From))
            .Code.ShouldBe(ErrorCodes.ValidationError);

    [Theory]
    [InlineData(0)]     // empty interval
    [InlineData(-60)]   // ends before it starts
    public void To_not_after_from_is_400_INVALID_INTERVAL(int minutes)
    {
        var ex = Should.Throw<DomainException>(() => ResourceSearchService.AvailabilityInterval(From, From.AddMinutes(minutes)));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Fact]
    public void One_minute_is_a_valid_interval() =>
        ResourceSearchService.AvailabilityInterval(From, From.AddMinutes(1)).ShouldNotBeNull();

    // ---- query string validation -------------------------------------------------------------------------

    [Fact]
    public void An_empty_filter_is_valid() => IsValid(new ResourceSearchFilter()).ShouldBeTrue();

    [Theory]
    [InlineData(ResourceType.DEVICE)]
    [InlineData(ResourceType.ROOM)]
    public void Both_defined_types_are_valid(ResourceType type) =>
        IsValid(new ResourceSearchFilter { Type = type }).ShouldBeTrue();

    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public void An_undefined_numeric_type_is_invalid(int type) =>
        IsValid(new ResourceSearchFilter { Type = (ResourceType)type }).ShouldBeFalse();

    [Fact]
    public void A_category_longer_than_60_characters_is_invalid() =>
        IsValid(new ResourceSearchFilter { Category = new string('x', 61) }).ShouldBeFalse();

    private static bool IsValid(object model) =>
        Validator.TryValidateObject(model, new ValidationContext(model), [], validateAllProperties: true);
}
