using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Identity;

/// <summary>US-05 (#9, FR-M1-09, UC-7): counts, utilisation and the range rules of the usage report.</summary>
public class UsageReportServiceTests
{
    // Monday 14 Dec 2026 – Friday 18 Dec 2026: 5 opening days of 10 h = 3000 opening minutes.
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Friday = new(2026, 12, 18);

    private static readonly ResourceSummary Oscilloscope = new(Guid.NewGuid(), "Oscilloscope 1", "DEVICE");
    private static readonly ResourceSummary Printer = new(Guid.NewGuid(), "3D Printer", "DEVICE");

    /// <summary>A local Istanbul time as an instant (Istanbul is UTC+3 all year).</summary>
    private static DateTimeOffset At(DateOnly day, int hour, int minute = 0) =>
        new(day.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.FromHours(3));

    private static ReservationSnapshot Lab(Guid resourceId, DateTimeOffset start, DateTimeOffset end, ReservationStatus status) =>
        new(Guid.NewGuid(), ReservationKind.LAB, resourceId, Guid.NewGuid(), start, end, "test", status, start.AddDays(-1));

    private static ReservationSnapshot Appointment(Guid id, DateTimeOffset start, ReservationStatus status) =>
        new(id, ReservationKind.APPOINTMENT, Guid.NewGuid(), Guid.NewGuid(), start, start.AddMinutes(20), "topic", status,
            start.AddDays(-1));

    private static UsageReportService Service(IdentityDbContext db, IEnumerable<ReservationSnapshot> reservations,
        IEnumerable<ResourceSummary>? resources = null, IEnumerable<ScheduleUsage>? schedules = null) =>
        new(new FakeStatistics(reservations.ToList()),
            new FakeResources(resources?.ToList() ?? new List<ResourceSummary> { Oscilloscope, Printer }),
            new FakeOfficeHours(schedules?.ToList() ?? new List<ScheduleUsage>()), db);

    [Fact]
    public async Task From_after_to_is_a_validation_error()
    {
        await using var db = IdentityTestDb.Create();

        var ex = await Should.ThrowAsync<DomainException>(() => Service(db, []).GetAsync(Friday, Monday, CancellationToken.None));

        ex.Status.ShouldBe(400);
        ex.Code.ShouldBe(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task No_data_gives_every_resource_with_zero_values()
    {
        await using var db = IdentityTestDb.Create();

        var report = await Service(db, []).GetAsync(Monday, Friday, CancellationToken.None);

        report.From.ShouldBe(Monday);
        report.To.ShouldBe(Friday);
        report.Resources.Count.ShouldBe(2);
        report.Resources.ShouldAllBe(r => r.UtilisationRate == 0 && r.ReservationCount == 0 && r.CancellationCount == 0);
        report.OfficeHours.ShouldBeEmpty();
    }

    [Fact]
    public async Task Used_reservations_count_and_fill_the_opening_hours()
    {
        await using var db = IdentityTestDb.Create();
        var reservations = new[]
        {
            Lab(Oscilloscope.Id, At(Monday, 10), At(Monday, 15), ReservationStatus.APPROVED),      // 300 min
            Lab(Oscilloscope.Id, At(Friday, 8), At(Friday, 18), ReservationStatus.COMPLETED),      // 600 min
            Lab(Oscilloscope.Id, At(Monday, 9), At(Monday, 10), ReservationStatus.CHECKED_IN),     // 60 min
            Lab(Oscilloscope.Id, At(Monday, 12), At(Monday, 13), ReservationStatus.CANCELLED),
            Lab(Oscilloscope.Id, At(Monday, 12), At(Monday, 13), ReservationStatus.PENDING),
            Lab(Oscilloscope.Id, At(Monday, 12), At(Monday, 13), ReservationStatus.REJECTED),
            Lab(Printer.Id, At(Monday, 7), At(Monday, 9), ReservationStatus.APPROVED),             // only 08–09 inside: 60 min
        };

        var report = await Service(db, reservations).GetAsync(Monday, Friday, CancellationToken.None);

        var scope = report.Resources.Single(r => r.ResourceId == Oscilloscope.Id);
        scope.ReservationCount.ShouldBe(3);
        scope.CancellationCount.ShouldBe(1);
        scope.UtilisationRate.ShouldBe(Math.Round(960.0 / 3000, 4));
        report.Resources.Single(r => r.ResourceId == Printer.Id).UtilisationRate.ShouldBe(Math.Round(60.0 / 3000, 4));
    }

    [Fact]
    public async Task Utilisation_is_at_most_1_and_zero_for_a_weekend_only_range()
    {
        await using var db = IdentityTestDb.Create();
        var reservations = new[]
        {
            Lab(Oscilloscope.Id, At(Monday, 8), At(Monday, 18), ReservationStatus.APPROVED),
            Lab(Oscilloscope.Id, At(Monday, 8), At(Monday, 18), ReservationStatus.APPROVED),   // the same hours twice
        };

        (await Service(db, reservations).GetAsync(Monday, Monday, CancellationToken.None))
            .Resources.Single(r => r.ResourceId == Oscilloscope.Id).UtilisationRate.ShouldBe(1);

        var saturday = new DateOnly(2026, 12, 19);
        var weekend = new[] { Lab(Oscilloscope.Id, At(saturday, 10), At(saturday, 12), ReservationStatus.APPROVED) };
        var report = await Service(db, weekend).GetAsync(saturday, saturday.AddDays(1), CancellationToken.None);
        var row = report.Resources.Single(r => r.ResourceId == Oscilloscope.Id);
        row.ReservationCount.ShouldBe(1);
        row.UtilisationRate.ShouldBe(0);
    }

    [Fact]
    public async Task Range_is_whole_istanbul_days()
    {
        UsageReportService.StartOfDay(Monday).ShouldBe(new DateTimeOffset(2026, 12, 13, 21, 0, 0, TimeSpan.Zero));
        UsageReportService.OpeningWindows(Monday, Friday.AddDays(2)).Count.ShouldBe(5);   // Saturday and Sunday are closed

        await using var db = IdentityTestDb.Create();
        var statistics = new FakeStatistics([]);
        await new UsageReportService(statistics, new FakeResources([]), new FakeOfficeHours([]), db)
            .GetAsync(Monday, Friday, CancellationToken.None);
        statistics.Asked.ShouldContain((ReservationKind.LAB, At(Monday, 0), At(Friday.AddDays(1), 0)));
    }

    [Fact]
    public async Task Office_hours_show_host_name_slots_booked_and_cancelled()
    {
        await using var db = IdentityTestDb.Create();
        var host = User.RegisterStudent($"{Guid.NewGuid():N}@ankarabilim.edu.tr", "Dr. Can Kaya", DateTimeOffset.UtcNow);
        host.SetPasswordHash("hash");
        db.Users.Add(host);
        await db.SaveChangesAsync();

        var approved = Guid.NewGuid();
        var completed = Guid.NewGuid();
        var cancelled = Guid.NewGuid();
        var schedule = new ScheduleUsage(Guid.NewGuid(), host.Id, ScheduleType.OFFICE_HOUR, SlotCount: 8,
            AppointmentIds: [approved, completed, cancelled]);
        var unknownHost = new ScheduleUsage(Guid.NewGuid(), Guid.NewGuid(), ScheduleType.SUPPORT, 4, []);
        var appointments = new[]
        {
            Appointment(approved, At(Monday, 10), ReservationStatus.APPROVED),
            Appointment(completed, At(Monday, 10, 20), ReservationStatus.COMPLETED),
            Appointment(cancelled, At(Monday, 10, 40), ReservationStatus.CANCELLED),
        };

        var report = await Service(db, appointments, schedules: [schedule, unknownHost])
            .GetAsync(Monday, Friday, CancellationToken.None);

        var row = report.OfficeHours.Single(r => r.ScheduleId == schedule.ScheduleId);
        row.HostName.ShouldBe("Dr. Can Kaya");
        row.Type.ShouldBe(ScheduleType.OFFICE_HOUR);
        row.SlotCount.ShouldBe(8);
        row.BookedCount.ShouldBe(2);
        row.CancelledCount.ShouldBe(1);
        var other = report.OfficeHours.Single(r => r.ScheduleId == unknownHost.ScheduleId);
        other.HostName.ShouldBe("Unknown host");
        (other.BookedCount, other.CancelledCount).ShouldBe((0, 0));
    }

    [Fact]
    public void Minutes_inside_counts_only_the_overlap()
    {
        var windows = UsageReportService.OpeningWindows(Monday, Monday);
        UsageReportService.MinutesInside(At(Monday, 6), At(Monday, 9), windows).ShouldBe(60);
        UsageReportService.MinutesInside(At(Monday, 17), At(Monday, 20), windows).ShouldBe(60);
        UsageReportService.MinutesInside(At(Monday, 19), At(Monday, 20), windows).ShouldBe(0);
    }

    // ---- fakes of the module contracts --------------------------------------------------------------

    private sealed class FakeStatistics(List<ReservationSnapshot> all) : IReservationStatistics
    {
        public List<(ReservationKind, DateTimeOffset, DateTimeOffset)> Asked { get; } = [];

        public Task<IReadOnlyList<ReservationSnapshot>> ListStartingInAsync(ReservationKind kind, DateTimeOffset from,
            DateTimeOffset to, CancellationToken ct = default)
        {
            Asked.Add((kind, from, to));
            return Task.FromResult<IReadOnlyList<ReservationSnapshot>>(
                all.Where(r => r.Kind == kind && r.StartsAt >= from && r.StartsAt < to).ToList());
        }
    }

    private sealed class FakeResources(List<ResourceSummary> all) : IResourceDirectory
    {
        public Task<IReadOnlyList<ResourceSummary>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ResourceSummary>>(all);
    }

    private sealed class FakeOfficeHours(List<ScheduleUsage> all) : IOfficeHourUsage
    {
        public Task<IReadOnlyList<ScheduleUsage>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScheduleUsage>>(all);
    }
}
