using System.ComponentModel.DataAnnotations;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;

namespace Bookademic.OfficeHours.Services;

/// <summary>OpenAPI NewOfficeHourSchedule (POST /office-hours body). Missing or malformed fields → 400 VALIDATION_ERROR.</summary>
public sealed class NewOfficeHourSchedule
{
    public const string TimePattern = "^([01][0-9]|2[0-3]):[0-5][0-9]$";

    // EnumDataType: a number such as "dayOfWeek": 9 is also bound by the JSON converter, so it must be rejected here (400).
    [Required, EnumDataType(typeof(ScheduleType))] public ScheduleType? Type { get; init; }
    [Required, EnumDataType(typeof(Weekday))] public Weekday? DayOfWeek { get; init; }

    [Required, RegularExpression(TimePattern, ErrorMessage = "Use HH:mm, e.g. 14:00.")]
    public string StartTime { get; init; } = "";

    [Required, RegularExpression(TimePattern, ErrorMessage = "Use HH:mm, e.g. 16:00.")]
    public string EndTime { get; init; } = "";

    [Required, Range(10, 120)] public int? SlotMinutes { get; init; }

    [Required, StringLength(120, MinimumLength = 1)] public string Location { get; init; } = "";

    /// <summary>Required when Type is TRAINING (checked in the service).</summary>
    [StringLength(60)] public string? DeviceCategory { get; init; }
}

/// <summary>OpenAPI OfficeHourSchedule.</summary>
public sealed record OfficeHourScheduleDto(
    Guid Id,
    Guid HostId,
    ScheduleType Type,
    Weekday DayOfWeek,
    string StartTime,
    string EndTime,
    int SlotMinutes,
    string Location,
    string? DeviceCategory,
    bool Active)
{
    public static OfficeHourScheduleDto From(OfficeHourSchedule s) =>
        new(s.Id, s.HostId, s.Type, s.DayOfWeek, s.StartTime.ToString("HH:mm"), s.EndTime.ToString("HH:mm"),
            s.SlotMinutes, s.Location, s.DeviceCategory, s.Active);
}

/// <summary>OpenAPI Slot. Available = not cancelled and no active reservation in M2. Cancelled = its day was cancelled (US-20).</summary>
public sealed record SlotDto(
    Guid Id,
    Guid ScheduleId,
    Guid HostId,
    ScheduleType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool Available,
    bool Cancelled);
