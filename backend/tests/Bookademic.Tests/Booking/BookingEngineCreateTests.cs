using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Booking;

/// <summary>
/// US-06 (#10): the checks CreateAsync makes BEFORE it touches the database (interval, eligibility policies).
/// The DbContext points to a server that does not exist; a test that reached the database would fail.
/// Overlap, insert and 23P01 are tested against a real PostgreSQL in IntegrationTests/Booking/ReservationsEndpointTests.
/// </summary>
public class BookingEngineCreateTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    private static BookingDbContext NoDatabase() =>
        new(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql("Host=database-not-used;Timeout=1").Options);

    private static BookingEngine Engine(params IEligibilityPolicy[] policies) =>
        new(NoDatabase(), policies, new RecordingPublisher(), new FakeTimeProvider(Now));

    private static CreateReservation Command(ReservationKind kind = ReservationKind.LAB, int startInHours = 1, int lengthInHours = 1) =>
        new(kind, Guid.NewGuid(), Guid.NewGuid(), Now.AddHours(startInHours), Now.AddHours(startInHours + lengthInHours),
            "test", ReservationStatus.PENDING);

    [Fact]
    public async Task Invalid_interval_is_rejected_before_any_policy_runs()
    {
        var policy = new FixedPolicy(ReservationKind.LAB, EligibilityResult.Ok);

        var ex = await Should.ThrowAsync<DomainException>(() => Engine(policy).CreateAsync(Command(startInHours: -2)));

        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
        policy.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(404, ErrorCodes.NotFound)]
    [InlineData(409, ErrorCodes.ResourceInMaintenance)]
    [InlineData(403, ErrorCodes.LabApprovalRequired)]
    [InlineData(403, ErrorCodes.TrainingRequired)]
    public async Task A_denying_policy_becomes_a_DomainException_with_its_status_and_code(int status, string code)
    {
        var policy = new FixedPolicy(ReservationKind.LAB, EligibilityResult.Deny(status, code, "denied"));

        var ex = await Should.ThrowAsync<DomainException>(() => Engine(policy).CreateAsync(Command()));

        ex.Status.ShouldBe(status);
        ex.Code.ShouldBe(code);
        ex.Detail.ShouldBe("denied");
    }

    [Fact]
    public async Task Only_policies_of_the_same_kind_are_asked()
    {
        var appointmentPolicy = new FixedPolicy(ReservationKind.APPOINTMENT, EligibilityResult.Deny(409, ErrorCodes.DailyAppointmentLimit));
        var labPolicy = new FixedPolicy(ReservationKind.LAB, EligibilityResult.Deny(403, ErrorCodes.TrainingRequired));

        var ex = await Should.ThrowAsync<DomainException>(() => Engine(appointmentPolicy, labPolicy).CreateAsync(Command()));

        ex.Code.ShouldBe(ErrorCodes.TrainingRequired);
        appointmentPolicy.Calls.ShouldBe(0);
        labPolicy.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task The_first_denying_policy_wins_and_later_ones_are_not_asked()
    {
        var first = new FixedPolicy(ReservationKind.LAB, EligibilityResult.Deny(409, ErrorCodes.ResourceInMaintenance));
        var second = new FixedPolicy(ReservationKind.LAB, EligibilityResult.Ok);

        await Should.ThrowAsync<DomainException>(() => Engine(first, second).CreateAsync(Command()));

        second.Calls.ShouldBe(0);
    }

    private sealed class FixedPolicy(ReservationKind kind, EligibilityResult result) : IEligibilityPolicy
    {
        public int Calls { get; private set; }
        public ReservationKind Kind => kind;

        public Task<EligibilityResult> CheckAsync(CreateReservation request, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class RecordingPublisher : IEventPublisher
    {
        public List<object> Published { get; } = [];

        public Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull
        {
            Published.Add(e);
            return Task.CompletedTask;
        }
    }
}
