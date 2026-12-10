using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;

namespace Bookademic.Tests.OfficeHours;

// US-20 (#24) – rules of POST /office-hours/{scheduleId}/cancellations (test plan §3.4, FR-M4-07, SRS C5).
public class DayCancellationRulesTests
{
    // ---- Reason: 5–500 characters after trimming ------------------------------------------------

    [Theory]
    [InlineData(5)]
    [InlineData(250)]
    [InlineData(500)]
    public void Reason_of_5_to_500_characters_is_accepted(int length) =>
        DayCancellationService.ValidateReason(new string('x', length)).Length.ShouldBe(length);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("          ")]
    [InlineData("abcd")]
    public void Missing_blank_or_short_reason_is_VALIDATION_ERROR(string? reason)
    {
        var ex = Should.Throw<DomainException>(() => DayCancellationService.ValidateReason(reason));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void Reason_of_501_characters_is_VALIDATION_ERROR() =>
        Should.Throw<DomainException>(() => DayCancellationService.ValidateReason(new string('x', 501)))
            .Code.ShouldBe(ErrorCodes.ValidationError);

    [Fact]
    public void Reason_is_trimmed() =>
        DayCancellationService.ValidateReason("  Conference  ").ShouldBe("Conference");

    // ---- Date: before today (Europe/Istanbul) → 400, today and later allowed ---------------------

    [Fact]
    public void Yesterday_is_VALIDATION_ERROR()
    {
        var today = new DateOnly(2026, 12, 10);
        var ex = Should.Throw<DomainException>(() => DayCancellationService.EnsureNotInThePast(today.AddDays(-1), today));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(30)]
    public void Today_and_later_are_allowed(int daysAhead)
    {
        var today = new DateOnly(2026, 12, 10);
        Should.NotThrow(() => DayCancellationService.EnsureNotInThePast(today.AddDays(daysAhead), today));
    }

    // ---- Who may cancel: SECRETARY, ADMIN or the host --------------------------------------------

    [Theory]
    [InlineData(Roles.Secretary)]
    [InlineData(Roles.Admin)]
    public void Secretary_and_admin_may_cancel_any_schedule(string role) =>
        Should.NotThrow(() => DayCancellationService.EnsureMayCancel(role, Guid.NewGuid(), Guid.NewGuid()));

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    public void The_host_may_cancel_their_own_schedule(string role)
    {
        var hostId = Guid.NewGuid();
        Should.NotThrow(() => DayCancellationService.EnsureMayCancel(role, hostId, hostId));
    }

    [Theory]
    [InlineData(Roles.Instructor)]
    [InlineData(Roles.ResearchAssistant)]
    [InlineData(Roles.Student)]
    [InlineData(null)]
    public void Anyone_else_is_FORBIDDEN(string? role)
    {
        var ex = Should.Throw<DomainException>(() =>
            DayCancellationService.EnsureMayCancel(role, Guid.NewGuid(), Guid.NewGuid()));
        ex.Status.ShouldBe(403);
        ex.Code.ShouldBe(ErrorCodes.Forbidden);
    }
}
