using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Events;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>US-04: each ADR-0003 event handler writes the right notification for the right users.</summary>
public class NotificationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private readonly FakeBookingEngine _booking = new();

    private static NotificationService Service(IdentityDbContext db) =>
        new(db, new FakeTimeProvider(Now), NullLogger<NotificationService>.Instance);

    private static async Task<Guid> AddUserAsync(IdentityDbContext db, string name = "Ayşe Yılmaz")
    {
        var user = User.RegisterStudent($"{Guid.NewGuid():N}@ankarabilim.edu.tr", name, Now);
        user.SetPasswordHash("hash");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private ReservationStatusChangedHandler StatusHandler(IdentityDbContext db, params IAppointmentLookup[] lookups) =>
        new(Service(db), _booking, lookups, NullLogger<ReservationStatusChangedHandler>.Instance);

    private static ReservationStatusChanged Change(ReservationSnapshot r, ReservationStatus from, ReservationStatus to,
        Guid changedBy, string? reason = null) =>
        new(r.Id, r.Kind, r.ResourceId, r.OwnerId, from, to, changedBy, Cause.USER, reason, Now);

    // ---- ReservationStatusChanged -----------------------------------------------------------------

    [Fact]
    public async Task Approval_writes_one_RESERVATION_APPROVED_for_the_owner()
    {
        await using var db = IdentityTestDb.Create();
        var owner = await AddUserAsync(db);
        var reservation = _booking.Add(owner);

        await StatusHandler(db).HandleAsync(Change(reservation, ReservationStatus.PENDING, ReservationStatus.APPROVED, Guid.NewGuid()), CancellationToken.None);

        var n = db.Notifications.ShouldHaveSingleItem();
        (n.UserId, n.Type, n.ReservationId).ShouldBe((owner, NotificationType.RESERVATION_APPROVED, reservation.Id));
        n.Message.ShouldBe("Your lab reservation for 14 Dec 2026, 10:00–11:00 was approved.");
    }

    [Fact]
    public async Task Rejection_text_contains_the_reason()
    {
        await using var db = IdentityTestDb.Create();
        var owner = await AddUserAsync(db);
        var reservation = _booking.Add(owner);

        await StatusHandler(db).HandleAsync(Change(reservation, ReservationStatus.PENDING, ReservationStatus.REJECTED,
            Guid.NewGuid(), "Device is booked for a course"), CancellationToken.None);

        db.Notifications.ShouldHaveSingleItem().Message.ShouldEndWith("Reason: Device is booked for a course");
    }

    [Fact]
    public async Task Student_cancelling_an_appointment_notifies_the_host_found_by_IAppointmentLookup()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db);
        var host = await AddUserAsync(db, "Dr. Can Kaya");
        var appointment = _booking.Add(student, ReservationKind.APPOINTMENT);

        await StatusHandler(db, new FakeAppointmentLookup(appointment.Id, host, student))
            .HandleAsync(Change(appointment, ReservationStatus.APPROVED, ReservationStatus.CANCELLED, student), CancellationToken.None);

        var n = db.Notifications.ShouldHaveSingleItem();
        (n.UserId, n.Type).ShouldBe((host, NotificationType.RESERVATION_CANCELLED));
        n.Message.ShouldStartWith("A student cancelled their appointment");
    }

    [Fact]
    public async Task Without_an_IAppointmentLookup_the_host_notification_is_skipped()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db);
        var appointment = _booking.Add(student, ReservationKind.APPOINTMENT);

        await StatusHandler(db).HandleAsync(Change(appointment, ReservationStatus.APPROVED, ReservationStatus.CANCELLED, student), CancellationToken.None);

        db.Notifications.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_that_needs_no_notification_writes_nothing()
    {
        await using var db = IdentityTestDb.Create();
        var owner = await AddUserAsync(db);
        var reservation = _booking.Add(owner);

        await StatusHandler(db).HandleAsync(Change(reservation, ReservationStatus.APPROVED, ReservationStatus.CHECKED_IN, Guid.NewGuid()), CancellationToken.None);

        db.Notifications.ShouldBeEmpty();
    }

    // ---- OfficeHourDayCancelled -------------------------------------------------------------------

    [Fact]
    public async Task Day_cancellation_notifies_every_affected_student_once_linked_to_their_appointment()
    {
        await using var db = IdentityTestDb.Create();
        var students = new[] { await AddUserAsync(db), await AddUserAsync(db), await AddUserAsync(db) };
        var appointments = students.Select(s => _booking.Add(s, ReservationKind.APPOINTMENT)).ToList();
        var e = new OfficeHourDayCancelled(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 14), "Faculty meeting",
            appointments.Select(a => a.Id).ToList(), [.. students, students[0]], Now);

        await new OfficeHourDayCancelledHandler(Service(db), _booking).HandleAsync(e, CancellationToken.None);

        var rows = db.Notifications.ToList();
        rows.Count.ShouldBe(3);
        rows.ShouldAllBe(n => n.Type == NotificationType.OFFICE_HOUR_CANCELLED);
        foreach (var (student, appointment) in students.Zip(appointments))
            rows.Single(n => n.UserId == student).ReservationId.ShouldBe(appointment.Id);
    }

    [Fact]
    public async Task Day_cancellation_still_notifies_a_student_whose_appointment_is_not_found()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db);
        var e = new OfficeHourDayCancelled(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 14), "Faculty meeting",
            [Guid.NewGuid()], [student], Now);

        await new OfficeHourDayCancelledHandler(Service(db), _booking).HandleAsync(e, CancellationToken.None);

        db.Notifications.ShouldHaveSingleItem().ReservationId.ShouldBeNull();
    }

    // ---- AppointmentRedirected --------------------------------------------------------------------

    [Fact]
    public async Task Redirection_notifies_the_student_with_the_new_appointment()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db);
        var newAppointment = _booking.Add(student, ReservationKind.APPOINTMENT);

        await new AppointmentRedirectedHandler(Service(db), _booking).HandleAsync(
            new AppointmentRedirected(Guid.NewGuid(), newAppointment.Id, student, Guid.NewGuid(), Now), CancellationToken.None);

        var n = db.Notifications.ShouldHaveSingleItem();
        (n.UserId, n.Type, n.ReservationId).ShouldBe((student, NotificationType.APPOINTMENT_REDIRECTED, newAppointment.Id));
    }

    // ---- TrainingGranted --------------------------------------------------------------------------

    [Fact]
    public async Task Training_notifies_every_approving_instructor_with_the_students_name()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db, "Ayşe Yılmaz");
        var instructors = new[] { await AddUserAsync(db), await AddUserAsync(db) };

        await new TrainingGrantedHandler(Service(db)).HandleAsync(
            new TrainingGranted(Guid.NewGuid(), student, "3D_PRINTER", Guid.NewGuid(), instructors, Now), CancellationToken.None);

        var rows = db.Notifications.ToList();
        rows.Select(n => n.UserId).ShouldBe(instructors, ignoreOrder: true);
        rows.ShouldAllBe(n => n.Type == NotificationType.TRAINING_GRANTED && n.ReservationId == null);
        rows[0].Message.ShouldStartWith("Ayşe Yılmaz completed the 3D_PRINTER training");
    }

    [Fact]
    public async Task Training_without_approving_instructors_notifies_nobody()
    {
        await using var db = IdentityTestDb.Create();
        var student = await AddUserAsync(db);

        await new TrainingGrantedHandler(Service(db)).HandleAsync(
            new TrainingGranted(Guid.NewGuid(), student, "3D_PRINTER", Guid.NewGuid(), [], Now), CancellationToken.None);

        db.Notifications.ShouldBeEmpty();
    }
}
