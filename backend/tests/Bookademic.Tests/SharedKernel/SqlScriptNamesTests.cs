using Bookademic.Booking.Core;
using Bookademic.Identity;
using Bookademic.Lab;
using Bookademic.OfficeHours;
using Bookademic.SharedKernel.Persistence;

namespace Bookademic.Tests.SharedKernel;

public class SqlScriptNamesTests
{
    [Fact]
    public void Booking_ships_its_table_script()
    {
        var names = SqlScriptRunner.ScriptNames(typeof(BookingModule).Assembly);
        names.ShouldContain("001_create_booking_tables.sql");
        SqlScriptRunner.ReadScript(typeof(BookingModule).Assembly, "001_create_booking_tables.sql")
            .ShouldContain("no_overlapping_active_reservations");
    }

    [Fact]
    public void Every_module_ships_at_least_its_schema_script_in_name_order()
    {
        foreach (var assembly in new[] { typeof(IdentityModule).Assembly, typeof(BookingModule).Assembly,
                     typeof(LabModule).Assembly, typeof(OfficeHoursModule).Assembly })
        {
            var names = SqlScriptRunner.ScriptNames(assembly);
            names.ShouldNotBeEmpty(assembly.GetName().Name);
            names.ShouldBe(names.OrderBy(n => n, StringComparer.Ordinal).ToList());
            names.ShouldAllBe(n => char.IsDigit(n[0]), "SQL files start with a number: 000_, 001_ …");
        }
    }
}
