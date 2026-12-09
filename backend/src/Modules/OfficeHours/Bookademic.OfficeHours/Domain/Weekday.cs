namespace Bookademic.OfficeHours.Domain;

/// <summary>OpenAPI DayOfWeek. Member names are the JSON and database values (MONDAY … SUNDAY).</summary>
public enum Weekday { MONDAY, TUESDAY, WEDNESDAY, THURSDAY, FRIDAY, SATURDAY, SUNDAY }

public static class WeekdayExtensions
{
    public static DayOfWeek ToDayOfWeek(this Weekday day) => day switch
    {
        Weekday.MONDAY => DayOfWeek.Monday,
        Weekday.TUESDAY => DayOfWeek.Tuesday,
        Weekday.WEDNESDAY => DayOfWeek.Wednesday,
        Weekday.THURSDAY => DayOfWeek.Thursday,
        Weekday.FRIDAY => DayOfWeek.Friday,
        Weekday.SATURDAY => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday
    };
}
