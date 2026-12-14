namespace Bookademic.SharedKernel.Time;

/// <summary>
/// Calendar rules use the Europe/Istanbul date (US-18 daily limit, US-20 "today or later").
/// Read the current time only through an injected <see cref="TimeProvider"/>, never DateTime.Now,
/// so tests can fix the clock.
/// </summary>
public static class Istanbul
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public static DateOnly DateOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    public static DateOnly Today(TimeProvider clock) => DateOf(clock.GetUtcNow());
}
