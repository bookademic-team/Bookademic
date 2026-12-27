using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Booking;

/// <summary>US-08 (#12): the FR-M2-08 state machine and the reason rules, without a database.</summary>
public class ReservationTransitionTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    private static Reservation InStatus(ReservationStatus status) =>
        new(Guid.NewGuid(), ReservationKind.LAB, Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddHours(1), null, status);

    // Every allowed transition of FR-M2-08 (docs/architecture/uml.md state table).
    public static TheoryData<ReservationStatus, ReservationStatus> Allowed => new()
    {
        { ReservationStatus.PENDING, ReservationStatus.APPROVED },
        { ReservationStatus.PENDING, ReservationStatus.REJECTED },
        { ReservationStatus.PENDING, ReservationStatus.CANCELLED },
        { ReservationStatus.APPROVED, ReservationStatus.CHECKED_IN },
        { ReservationStatus.APPROVED, ReservationStatus.CANCELLED },
        { ReservationStatus.APPROVED, ReservationStatus.COMPLETED },
        { ReservationStatus.APPROVED, ReservationStatus.NO_SHOW },
        { ReservationStatus.CHECKED_IN, ReservationStatus.COMPLETED },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Allowed_transition_changes_the_status_and_returns_the_history_row(ReservationStatus from, ReservationStatus to)
    {
        var r = InStatus(from);
        var by = Guid.NewGuid();

        var change = r.MoveTo(to, by, "reason text");

        r.Status.ShouldBe(to);
        change.ReservationId.ShouldBe(r.Id);
        change.FromStatus.ShouldBe(from);
        change.ToStatus.ShouldBe(to);
        change.ChangedBy.ShouldBe(by);
        change.Reason.ShouldBe("reason text");
    }

    [Fact]
    public void Every_other_transition_is_409_INVALID_STATE_TRANSITION_and_keeps_the_status()
    {
        var allowed = Allowed.Select(row => ((ReservationStatus)row[0], (ReservationStatus)row[1])).ToHashSet();
        var checkedPairs = 0;

        foreach (var from in Enum.GetValues<ReservationStatus>())
            foreach (var to in Enum.GetValues<ReservationStatus>())
            {
                if (allowed.Contains((from, to))) continue;
                var r = InStatus(from);

                var ex = Should.Throw<DomainException>(() => r.MoveTo(to, Guid.NewGuid(), null));

                ex.Status.ShouldBe(409);
                ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
                r.Status.ShouldBe(from);
                checkedPairs++;
            }

        checkedPairs.ShouldBe(7 * 7 - 8);
    }

    [Theory]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    [InlineData(ReservationStatus.COMPLETED)]
    [InlineData(ReservationStatus.NO_SHOW)]
    public void Final_states_have_no_way_out(ReservationStatus final) =>
        Enum.GetValues<ReservationStatus>().ShouldAllBe(to => !Reservation.CanMove(final, to));

    [Fact]
    public void Reason_is_trimmed() =>
        ReservationRules.RequireReason("  Device is reserved for a course  ").ShouldBe("Device is reserved for a course");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("abcd")]
    public void Reason_shorter_than_5_characters_is_400_VALIDATION_ERROR(string? input)
    {
        var ex = Should.Throw<DomainException>(() => ReservationRules.RequireReason(input));
        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public void Reason_of_5_and_500_characters_is_accepted_501_is_not()
    {
        ReservationRules.RequireReason("abcde").ShouldBe("abcde");
        ReservationRules.RequireReason(new string('x', 500)).Length.ShouldBe(500);
        Should.Throw<DomainException>(() => ReservationRules.RequireReason(new string('x', 501)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" Training done ", "Training done")]
    public void Optional_reason_is_trimmed_and_blank_means_none(string? input, string? expected) =>
        ReservationRules.NormalizeReason(input).ShouldBe(expected);

    [Fact]
    public void Optional_reason_longer_than_500_is_400() =>
        Should.Throw<DomainException>(() => ReservationRules.NormalizeReason(new string('x', 501))).Status.ShouldBe(400);
}
