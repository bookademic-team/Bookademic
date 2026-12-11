using Bookademic.OfficeHours.Services;

namespace Bookademic.Tests.OfficeHours;

// US-19 (#23) – GET /appointments/incoming?date= reads one Europe/Istanbul date.
public class IncomingDayTests
{
    [Fact]
    public void A_date_is_the_Istanbul_day_in_UTC()
    {
        // 9 Dec 2026 in Istanbul (UTC+3) = 8 Dec 21:00 UTC → 9 Dec 21:00 UTC.
        var (start, end) = DailyAppointmentLimitPolicy.IstanbulDay(new DateOnly(2026, 12, 9));
        start.ShouldBe(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero));
        end.ShouldBe(new DateTimeOffset(2026, 12, 9, 21, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void A_date_and_an_instant_on_that_date_give_the_same_day()
    {
        var instant = new DateTimeOffset(2026, 12, 9, 23, 59, 0, TimeSpan.Zero); // 02:59 on 10 Dec in Istanbul
        DailyAppointmentLimitPolicy.IstanbulDay(new DateOnly(2026, 12, 10))
            .ShouldBe(DailyAppointmentLimitPolicy.IstanbulDay(instant));
    }
}
