using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Time;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.SharedKernel;

public class SnakeCaseNamingTests
{
    [Theory]
    [InlineData("Reservations", "reservations")]
    [InlineData("StatusChange", "status_change")]
    [InlineData("ResourceId", "resource_id")]
    [InlineData("PK_Reservations", "pk_reservations")]
    [InlineData("IX_Reservations_Kind_Status", "ix_reservations_kind_status")]
    [InlineData("HTTPStatus", "http_status")]
    [InlineData("Address2Line", "address2_line")]
    public void Converts_PascalCase_to_snake_case(string input, string expected) =>
        SnakeCaseNaming.ToSnakeCase(input).ShouldBe(expected);
}

public class IstanbulTests
{
    [Fact]
    public void Late_evening_UTC_is_already_the_next_day_in_Istanbul()
    {
        // 22:30 UTC = 01:30 next day in Istanbul (UTC+3, no DST since 2016)
        Istanbul.DateOf(new DateTimeOffset(2026, 12, 9, 22, 30, 0, TimeSpan.Zero))
            .ShouldBe(new DateOnly(2026, 12, 10));
    }

    [Fact]
    public void Today_uses_the_injected_clock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 20, 59, 0, TimeSpan.Zero));
        Istanbul.Today(clock).ShouldBe(new DateOnly(2026, 12, 14));
    }
}

public class ErrorCodeTests
{
    [Theory]
    [InlineData(400, "VALIDATION_ERROR")]
    [InlineData(401, "UNAUTHORIZED")]
    [InlineData(403, "FORBIDDEN")]
    [InlineData(404, "NOT_FOUND")]
    public void Default_code_for_status(int status, string code) => ErrorCodes.ForStatus(status).ShouldBe(code);

    [Fact]
    public void No_default_code_for_409_the_thrower_must_name_it() => ErrorCodes.ForStatus(409).ShouldBeNull();

    [Fact]
    public void DomainException_keeps_status_and_code()
    {
        var e = DomainException.Conflict(ErrorCodes.SlotUnavailable, "taken");
        e.Status.ShouldBe(409);
        e.Code.ShouldBe("SLOT_UNAVAILABLE");
        e.Detail.ShouldBe("taken");
    }
}
