using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Booking;

/// <summary>
/// US-08 (#12) and US-09 (#13): the status changes of BookingEngine and the queries of ReservationQueryService,
/// on an in-memory BookingDbContext (same pattern as Identity/IdentityTestDb).
/// What needs PostgreSQL (EXCLUDE / 23P01, the overlap check, xmin races) stays in IntegrationTests.
/// </summary>
public class BookingInMemoryTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero); // 10:00 Istanbul
    private static readonly Guid Student = Guid.NewGuid();
    private static readonly Guid Assistant = Guid.NewGuid();

    private readonly BookingDbContext _db = new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseInMemoryDatabase($"booking-{Guid.NewGuid()}")
        .Options);

    private readonly RecordingPublisher _events = new();

    private BookingEngine Engine() => new(_db, [], _events, new FakeTimeProvider(Now));

    private ReservationQueryService Queries() => new(_db);

    private async Task<Reservation> AddAsync(ReservationStatus status = ReservationStatus.PENDING,
        ReservationKind kind = ReservationKind.LAB, Guid? owner = null, int startInHours = 24)
    {
        var start = Now.AddHours(startInHours);
        var r = new Reservation(Guid.NewGuid(), kind, Guid.NewGuid(), owner ?? Student, start, start.AddHours(1),
            "test", status);
        _db.Reservations.Add(r);
        _db.StatusChanges.Add(new StatusChange(r.Id, null, status, owner ?? Student, null));
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return r;
    }

    // ---- approve / reject / complete (TransitionAsync) -----------------------------------------------

    [Fact]
    public async Task Approve_moves_PENDING_to_APPROVED_writes_history_and_publishes_the_event()
    {
        var r = await AddAsync();

        var result = await Engine().ApproveAsync(r.Id, Assistant);

        result.Status.ShouldBe(ReservationStatus.APPROVED);
        (await _db.Reservations.SingleAsync(x => x.Id == r.Id)).Status.ShouldBe(ReservationStatus.APPROVED);
        var history = await _db.StatusChanges.Where(s => s.ReservationId == r.Id).ToListAsync();
        history.Count.ShouldBe(2);
        history.ShouldContain(s => s.FromStatus == ReservationStatus.PENDING && s.ToStatus == ReservationStatus.APPROVED
                                   && s.ChangedBy == Assistant);

        var e = _events.Published.OfType<ReservationStatusChanged>().Single();
        e.ReservationId.ShouldBe(r.Id);
        e.From.ShouldBe(ReservationStatus.PENDING);
        e.To.ShouldBe(ReservationStatus.APPROVED);
        e.Cause.ShouldBe(Cause.USER);
        e.OccurredAt.ShouldBe(Now);
    }

    [Fact]
    public async Task Reject_stores_the_trimmed_reason()
    {
        var r = await AddAsync();

        var result = await Engine().RejectAsync(r.Id, Assistant, "  Device is booked for a course  ");

        result.Status.ShouldBe(ReservationStatus.REJECTED);
        (await _db.StatusChanges.SingleAsync(s => s.ReservationId == r.Id && s.ToStatus == ReservationStatus.REJECTED))
            .Reason.ShouldBe("Device is booked for a course");
        _events.Published.OfType<ReservationStatusChanged>().Single().Reason.ShouldBe("Device is booked for a course");
    }

    [Fact]
    public async Task Reject_without_a_valid_reason_is_400_and_changes_nothing()
    {
        var r = await AddAsync();

        var ex = await Should.ThrowAsync<DomainException>(() => Engine().RejectAsync(r.Id, Assistant, "abc"));

        ex.Status.ShouldBe(400);
        (await _db.Reservations.SingleAsync(x => x.Id == r.Id)).Status.ShouldBe(ReservationStatus.PENDING);
        _events.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Complete_moves_APPROVED_to_COMPLETED_with_the_given_cause()
    {
        var r = await AddAsync(ReservationStatus.APPROVED, ReservationKind.APPOINTMENT);

        var result = await Engine().CompleteAsync(r.Id, Assistant, Cause.AUTO_COMPLETED, "   ");

        result.Status.ShouldBe(ReservationStatus.COMPLETED);
        var e = _events.Published.OfType<ReservationStatusChanged>().Single();
        e.Cause.ShouldBe(Cause.AUTO_COMPLETED);
        e.Reason.ShouldBeNull();
    }

    [Theory]
    [InlineData(ReservationStatus.APPROVED)]
    [InlineData(ReservationStatus.REJECTED)]
    [InlineData(ReservationStatus.CANCELLED)]
    public async Task Approve_of_a_reservation_that_is_not_PENDING_is_409(ReservationStatus status)
    {
        var r = await AddAsync(status);

        var ex = await Should.ThrowAsync<DomainException>(() => Engine().ApproveAsync(r.Id, Assistant));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        _events.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_reservation_is_404()
    {
        var ex = await Should.ThrowAsync<DomainException>(() => Engine().ApproveAsync(Guid.NewGuid(), Assistant));
        ex.Status.ShouldBe(404);
    }

    // ---- US-08 findings: requests whose start time has passed ------------------------------------------

    [Theory]
    [InlineData(0)]     // starts right now
    [InlineData(-2)]    // started two hours ago
    [InlineData(-48)]   // last week's request still in the queue
    public async Task Approve_after_the_start_time_is_409_and_changes_nothing(int startInHours)
    {
        var r = await AddAsync(startInHours: startInHours);

        var ex = await Should.ThrowAsync<DomainException>(() => Engine().ApproveAsync(r.Id, Assistant));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        (await _db.Reservations.SingleAsync(x => x.Id == r.Id)).Status.ShouldBe(ReservationStatus.PENDING);
        _events.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reject_after_the_start_time_is_still_allowed()
    {
        var r = await AddAsync(startInHours: -2);

        (await Engine().RejectAsync(r.Id, Assistant, "Too late to review")).Status.ShouldBe(ReservationStatus.REJECTED);
    }

    [Fact]
    public async Task Expiry_closes_only_PENDING_requests_that_have_started()
    {
        var started = await AddAsync(startInHours: -1);
        var startsNow = await AddAsync(startInHours: 0);
        var future = await AddAsync(startInHours: 1);
        var approvedStarted = await AddAsync(ReservationStatus.APPROVED, startInHours: -1);

        var closed = await Engine().ExpireStartedRequestsAsync();

        closed.ShouldBe(2);
        (await _db.Reservations.SingleAsync(x => x.Id == started.Id)).Status.ShouldBe(ReservationStatus.CANCELLED);
        (await _db.Reservations.SingleAsync(x => x.Id == startsNow.Id)).Status.ShouldBe(ReservationStatus.CANCELLED);
        (await _db.Reservations.SingleAsync(x => x.Id == future.Id)).Status.ShouldBe(ReservationStatus.PENDING);
        (await _db.Reservations.SingleAsync(x => x.Id == approvedStarted.Id)).Status.ShouldBe(ReservationStatus.APPROVED);
    }

    [Fact]
    public async Task Expiry_writes_the_history_row_by_the_owner_and_publishes_Cause_EXPIRED()
    {
        var r = await AddAsync(startInHours: -1);

        await Engine().ExpireStartedRequestsAsync();

        var row = await _db.StatusChanges.SingleAsync(s => s.ReservationId == r.Id && s.ToStatus == ReservationStatus.CANCELLED);
        row.FromStatus.ShouldBe(ReservationStatus.PENDING);
        row.ChangedBy.ShouldBe(Student);
        row.Reason.ShouldBe("Expired: not approved before the start time");

        var e = _events.Published.OfType<ReservationStatusChanged>().Single();
        e.Cause.ShouldBe(Cause.EXPIRED);
        e.OwnerId.ShouldBe(Student);
    }

    [Fact]
    public async Task Expiry_with_nothing_to_close_returns_0() =>
        (await Engine().ExpireStartedRequestsAsync()).ShouldBe(0);

    // ---- cancel (US-09) --------------------------------------------------------------------------------

    [Fact]
    public async Task Cancel_before_the_start_is_CANCELLED_with_the_cause_of_the_caller()
    {
        var r = await AddAsync(ReservationStatus.APPROVED, ReservationKind.APPOINTMENT);

        var result = await Engine().CancelAsync(r.Id, Student, Cause.USER, " Exam moved ");

        result.Status.ShouldBe(ReservationStatus.CANCELLED);
        var e = _events.Published.OfType<ReservationStatusChanged>().Single();
        e.Cause.ShouldBe(Cause.USER);
        e.Reason.ShouldBe("Exam moved");
    }

    [Fact]
    public async Task Cancel_after_the_start_is_409_CANCELLATION_WINDOW_PASSED()
    {
        var r = await AddAsync(ReservationStatus.APPROVED, startInHours: -1);

        var ex = await Should.ThrowAsync<DomainException>(() => Engine().CancelAsync(r.Id, Student, Cause.USER, null));

        ex.Code.ShouldBe(ErrorCodes.CancellationWindowPassed);
    }

    [Fact]
    public async Task Cancel_of_an_unknown_reservation_is_404() =>
        (await Should.ThrowAsync<DomainException>(() => Engine().CancelAsync(Guid.NewGuid(), Student, Cause.USER, null)))
        .Status.ShouldBe(404);

    // ---- read methods ----------------------------------------------------------------------------------

    [Fact]
    public async Task Read_methods_see_only_what_they_should()
    {
        var pending = await AddAsync();
        var approved = await AddAsync(ReservationStatus.APPROVED);
        var cancelled = await AddAsync(ReservationStatus.CANCELLED);
        var engine = Engine();

        (await engine.GetAsync(pending.Id))!.Status.ShouldBe(ReservationStatus.PENDING);
        (await engine.GetAsync(Guid.NewGuid())).ShouldBeNull();

        (await engine.HasActiveReservationAsync(pending.ResourceId)).ShouldBeTrue();
        (await engine.HasActiveReservationAsync(cancelled.ResourceId)).ShouldBeFalse();

        (await engine.CountApprovedAsync(Student, [approved.ResourceId, pending.ResourceId])).ShouldBe(1);
        (await engine.CountApprovedAsync(Guid.NewGuid(), [approved.ResourceId])).ShouldBe(0);
    }

    // ---- ReservationQueryService (GET /reservations, history) ------------------------------------------

    [Fact]
    public async Task A_student_sees_only_own_reservations_ordered_by_start()
    {
        var later = await AddAsync(startInHours: 48);
        var earlier = await AddAsync(startInHours: 24);
        await AddAsync(owner: Guid.NewGuid());

        var list = await Queries().ListAsync(Student, isLabManager: false, new ReservationFilter(), default);

        list.Select(r => r.Id).ShouldBe(new[] { earlier.Id, later.Id });
    }

    [Fact]
    public async Task A_lab_manager_sees_every_LAB_reservation_but_not_other_peoples_appointments()
    {
        var someonesLab = await AddAsync(owner: Guid.NewGuid());
        var someonesAppointment = await AddAsync(ReservationStatus.APPROVED, ReservationKind.APPOINTMENT, Guid.NewGuid());

        var ids = (await Queries().ListAsync(Assistant, isLabManager: true, new ReservationFilter(), default))
            .Select(r => r.Id).ToList();

        ids.ShouldContain(someonesLab.Id);
        ids.ShouldNotContain(someonesAppointment.Id);
    }

    [Fact]
    public async Task Kind_status_and_window_filters_combine()
    {
        var pendingLab = await AddAsync(startInHours: 24);
        await AddAsync(ReservationStatus.APPROVED, startInHours: 24);
        await AddAsync(ReservationStatus.PENDING, ReservationKind.APPOINTMENT, startInHours: 24);
        await AddAsync(startInHours: 72); // outside the window

        var filter = new ReservationFilter
        {
            Kind = ReservationKind.LAB,
            Status = ReservationStatus.PENDING,
            From = Now.AddHours(23),
            To = Now.AddHours(30),
        };
        var list = await Queries().ListAsync(Student, isLabManager: false, filter, default);

        list.Select(r => r.Id).ShouldBe(new[] { pendingLab.Id });
    }

    [Theory]
    [InlineData(0, ErrorCodes.InvalidInterval)]     // to == from
    [InlineData(-1, ErrorCodes.InvalidInterval)]    // to before from
    public async Task To_not_after_from_is_400(int hours, string code)
    {
        var filter = new ReservationFilter { From = Now, To = Now.AddHours(hours) };
        (await Should.ThrowAsync<DomainException>(() => Queries().ListAsync(Student, false, filter, default)))
            .Code.ShouldBe(code);
    }

    [Fact]
    public async Task Undefined_enum_values_in_the_filter_are_400_VALIDATION_ERROR()
    {
        var kind = new ReservationFilter { Kind = (ReservationKind)9 };
        var status = new ReservationFilter { Status = (ReservationStatus)7 };

        (await Should.ThrowAsync<DomainException>(() => Queries().ListAsync(Student, false, kind, default)))
            .Code.ShouldBe(ErrorCodes.ValidationError);
        (await Should.ThrowAsync<DomainException>(() => Queries().ListAsync(Student, false, status, default)))
            .Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task History_lists_every_change_of_one_reservation()
    {
        var r = await AddAsync();
        await AddAsync(); // another reservation's history is not included
        await Engine().RejectAsync(r.Id, Assistant, "Booked for a course");

        var history = await Queries().HistoryAsync(r.Id, default);

        history.Count.ShouldBe(2);
        history.ShouldContain(h => h.From == null && h.To == ReservationStatus.PENDING);
        history.ShouldContain(h => h.From == ReservationStatus.PENDING && h.To == ReservationStatus.REJECTED
                                   && h.Reason == "Booked for a course" && h.ChangedBy == Assistant);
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
