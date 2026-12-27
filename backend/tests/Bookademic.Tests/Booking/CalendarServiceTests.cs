using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Booking.Core.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Tests.Booking;

/// <summary>
/// US-10 (#14, FR-M2-11): the rules of GET /me/calendar on an in-memory BookingDbContext.
/// The real describers of M3/M4 and the endpoint are tested against PostgreSQL in IntegrationTests/Booking/CalendarEndpointTests.
/// </summary>
public class CalendarServiceTests
{
    private static readonly DateTimeOffset Monday = new(2030, 1, 6, 21, 0, 0, TimeSpan.Zero); // Mon 7 Jan 2030 00:00 Istanbul
    private static readonly Guid Student = Guid.NewGuid();

    private readonly BookingDbContext _db = new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseInMemoryDatabase($"calendar-{Guid.NewGuid()}")
        .Options);

    private async Task<Reservation> AddAsync(ReservationKind kind, double startHours, Guid? owner = null,
        ReservationStatus status = ReservationStatus.APPROVED, int minutes = 30)
    {
        var start = Monday.AddHours(startHours);
        var r = new Reservation(Guid.NewGuid(), kind, Guid.NewGuid(), owner ?? Student, start, start.AddMinutes(minutes), null, status);
        _db.Reservations.Add(r);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return r;
    }

    private CalendarService Service(params IReservationDescriber[] describers) => new(_db, describers);

    private Task<IReadOnlyList<CalendarEntryDto>> WeekAsync(CalendarService service) =>
        service.GetAsync(Student, Monday, Monday.AddDays(7), default);

    [Fact]
    public async Task Lists_my_bookings_of_the_week_in_time_order()
    {
        var thursdayLab = await AddAsync(ReservationKind.LAB, 3 * 24 + 10);
        var mondayAppointment = await AddAsync(ReservationKind.APPOINTMENT, 10);
        var tuesdayTraining = await AddAsync(ReservationKind.APPOINTMENT, 24 + 9);

        var entries = await WeekAsync(Service());

        entries.Select(e => e.ReservationId).ShouldBe([mondayAppointment.Id, tuesdayTraining.Id, thursdayLab.Id]);
    }

    [Fact]
    public async Task Never_shows_another_users_bookings()
    {
        var mine = await AddAsync(ReservationKind.LAB, 10);
        await AddAsync(ReservationKind.LAB, 10, owner: Guid.NewGuid());
        await AddAsync(ReservationKind.APPOINTMENT, 12, owner: Guid.NewGuid());

        var entries = await WeekAsync(Service());

        entries.Single().ReservationId.ShouldBe(mine.Id);
    }

    [Fact]
    public async Task Keeps_only_bookings_that_overlap_the_range()
    {
        await AddAsync(ReservationKind.LAB, -2);                        // Sunday before: ends before the range
        var acrossStart = await AddAsync(ReservationKind.LAB, -0.25);   // 23:45–00:15: overlaps the start
        var lastMinute = await AddAsync(ReservationKind.LAB, 7 * 24 - 0.5); // Sunday 23:30
        await AddAsync(ReservationKind.LAB, 7 * 24);                    // next Monday 00:00: [from, to) excludes it

        var entries = await WeekAsync(Service());

        entries.Select(e => e.ReservationId).ShouldBe([acrossStart.Id, lastMinute.Id]);
    }

    [Fact]
    public async Task Shows_every_status_so_cancelled_and_rejected_ones_are_visible()
    {
        await AddAsync(ReservationKind.LAB, 9, status: ReservationStatus.PENDING);
        await AddAsync(ReservationKind.LAB, 10, status: ReservationStatus.REJECTED);
        await AddAsync(ReservationKind.APPOINTMENT, 11, status: ReservationStatus.CANCELLED);
        await AddAsync(ReservationKind.APPOINTMENT, 12, status: ReservationStatus.COMPLETED);

        var entries = await WeekAsync(Service());

        entries.Select(e => e.Status).ShouldBe([ReservationStatus.PENDING, ReservationStatus.REJECTED,
            ReservationStatus.CANCELLED, ReservationStatus.COMPLETED]);
    }

    [Fact]
    public async Task Uses_the_title_and_schedule_type_from_the_module_describers()
    {
        var lab = await AddAsync(ReservationKind.LAB, 9);
        var training = await AddAsync(ReservationKind.APPOINTMENT, 10);

        var entries = await WeekAsync(Service(
            new FixedDescriber(ReservationKind.LAB, new ReservationDescription("Rigol DS1054Z – B-204")),
            new FixedDescriber(ReservationKind.APPOINTMENT, new ReservationDescription("Oscilloscope training – B-204", "TRAINING"))));

        var labEntry = entries.Single(e => e.ReservationId == lab.Id);
        labEntry.Kind.ShouldBe(ReservationKind.LAB);
        labEntry.Title.ShouldBe("Rigol DS1054Z – B-204");
        labEntry.ScheduleType.ShouldBeNull();
        var trainingEntry = entries.Single(e => e.ReservationId == training.Id);
        trainingEntry.Kind.ShouldBe(ReservationKind.APPOINTMENT);
        trainingEntry.Title.ShouldBe("Oscilloscope training – B-204");
        trainingEntry.ScheduleType.ShouldBe("TRAINING");
    }

    [Fact]
    public async Task A_describer_only_sees_reservations_of_its_own_kind()
    {
        await AddAsync(ReservationKind.LAB, 9);
        await AddAsync(ReservationKind.APPOINTMENT, 10);
        var labDescriber = new FixedDescriber(ReservationKind.LAB, new ReservationDescription("Device"));

        await WeekAsync(Service(labDescriber));

        labDescriber.Seen.ShouldAllBe(r => r.Kind == ReservationKind.LAB);
        labDescriber.Seen.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Falls_back_to_a_plain_title_when_no_module_describes_the_booking()
    {
        await AddAsync(ReservationKind.LAB, 9);
        await AddAsync(ReservationKind.APPOINTMENT, 10);

        var entries = await WeekAsync(Service());

        entries.Select(e => e.Title).ShouldBe(["Lab reservation", "Appointment"]);
    }

    [Fact]
    public async Task An_empty_week_is_an_empty_list() =>
        (await WeekAsync(Service())).ShouldBeEmpty();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task To_not_after_from_is_400_INVALID_INTERVAL(int days)
    {
        var ex = await Should.ThrowAsync<DomainException>(() => Service().GetAsync(Student, Monday, Monday.AddDays(days), default));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.InvalidInterval);
    }

    [Theory]
    [InlineData(ScheduleType.OFFICE_HOUR, null, "Office hour – A-312")]
    [InlineData(ScheduleType.SUPPORT, null, "Support hour – A-312")]
    [InlineData(ScheduleType.TRAINING, "Oscilloscope", "Oscilloscope training – A-312")]
    [InlineData(ScheduleType.TRAINING, null, "Training – A-312")]
    public void Appointment_titles_name_the_schedule_type(ScheduleType type, string? category, string expected) =>
        AppointmentDescriber.Title(type, "A-312", category).ShouldBe(expected);

    private sealed class FixedDescriber(ReservationKind kind, ReservationDescription description) : IReservationDescriber
    {
        public List<ReservationSnapshot> Seen { get; } = [];
        public ReservationKind Kind => kind;

        public Task<IReadOnlyDictionary<Guid, ReservationDescription>> DescribeAsync(
            IReadOnlyCollection<ReservationSnapshot> reservations, CancellationToken ct = default)
        {
            Seen.AddRange(reservations);
            return Task.FromResult<IReadOnlyDictionary<Guid, ReservationDescription>>(
                reservations.ToDictionary(r => r.Id, _ => description));
        }
    }
}
