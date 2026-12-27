using System.Globalization;

namespace Bookademic.SharedKernel.Time;

/// <summary>
/// The last day of the current semester (Europe/Istanbul date, that day included). Used by the validity of a
/// training authorization (US-14, M3) and by the slot generation of office hours (US-17, M4).
/// </summary>
public static class SemesterEnd
{
    /// <summary>appsettings: "Semester": { "EndDate": "2027-01-31" }, environment variable Semester__EndDate (SRS C5).</summary>
    public const string ConfigurationKey = "Semester:EndDate";

    /// <summary>
    /// The configured semester end (Semester:EndDate) when it is set and not in the past.
    /// Otherwise the usual end of the running semester: 30 June for Feb–Jun, 31 January for Jul–Jan.
    /// </summary>
    public static DateOnly For(DateOnly today, string? configured)
    {
        if (DateOnly.TryParseExact(configured, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
            && end >= today)
            return end;

        return today.Month switch
        {
            1 => new DateOnly(today.Year, 1, 31),
            >= 2 and <= 6 => new DateOnly(today.Year, 6, 30),
            _ => new DateOnly(today.Year + 1, 1, 31)
        };
    }
}
