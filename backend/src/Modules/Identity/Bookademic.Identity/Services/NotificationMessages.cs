using System.Globalization;
using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.SharedKernel.Time;

namespace Bookademic.Identity.Services;

/// <summary>The English texts of the notifications (ADR-0003 §2). Times are shown in Europe/Istanbul.</summary>
public static class NotificationMessages
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    public static string When(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var start = TimeZoneInfo.ConvertTime(startsAt, Istanbul.Zone);
        var end = TimeZoneInfo.ConvertTime(endsAt, Istanbul.Zone);
        return start.Date == end.Date
            ? $"{start.ToString("d MMM yyyy, HH:mm", En)}–{end.ToString("HH:mm", En)}"
            : $"{start.ToString("d MMM yyyy, HH:mm", En)} – {end.ToString("d MMM yyyy, HH:mm", En)}";
    }

    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", En);

    /// <summary>Text for a reservation status change. <paramref name="reservation"/> is null if M2 no longer finds it.</summary>
    public static string ForStatusChange(NotificationType type, Recipient recipient, ReservationStatusChanged e,
        ReservationSnapshot? reservation)
    {
        var what = e.Kind == ReservationKind.LAB ? "lab reservation" : "appointment";
        var when = reservation is null ? "" : $" for {When(reservation.StartsAt, reservation.EndsAt)}";
        var reason = string.IsNullOrWhiteSpace(e.Reason) ? "" : $" Reason: {e.Reason.Trim()}";

        return type switch
        {
            NotificationType.RESERVATION_APPROVED => $"Your {what}{when} was approved.",
            NotificationType.RESERVATION_REJECTED => $"Your {what}{when} was rejected.{reason}",
            NotificationType.RESERVATION_CANCELLED when recipient == Recipient.Host =>
                $"A student cancelled their appointment{when}.{reason}",
            NotificationType.RESERVATION_CANCELLED when e.Cause == Cause.MAINTENANCE =>
                $"Your {what}{when} was cancelled because the device or room is in maintenance.{reason}",
            NotificationType.RESERVATION_CANCELLED when e.Cause == Cause.EXPIRED =>
                $"Your {what} request{when} was not approved before its start time and was closed.",
            NotificationType.RESERVATION_CANCELLED => $"Your {what}{when} was cancelled.{reason}",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a reservation status notification.")
        };
    }

    public static string OfficeHourCancelled(DateOnly date, string reason) =>
        $"The office hours on {Date(date)} were cancelled and your appointment was cancelled. Reason: {reason.Trim()}";

    public static string AppointmentRedirected(ReservationSnapshot? newAppointment) =>
        newAppointment is null
            ? "Your appointment was redirected to a research assistant's support hour."
            : $"Your appointment was redirected to a research assistant's support hour on {When(newAppointment.StartsAt, newAppointment.EndsAt)}.";

    public static string TrainingGranted(string? studentName, string deviceCategory) =>
        $"{studentName ?? "A student you approved"} completed the {deviceCategory} training and may now reserve {deviceCategory} devices.";
}
