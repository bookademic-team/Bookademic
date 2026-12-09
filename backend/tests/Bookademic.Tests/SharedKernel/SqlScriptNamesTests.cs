using System.Reflection;
using Bookademic.Booking.Core;
using Bookademic.Identity;
using Bookademic.Lab;
using Bookademic.OfficeHours;
using Bookademic.SharedKernel.Persistence;

namespace Bookademic.Tests.SharedKernel;

/// <summary>
/// Guards the SQL file rules of backend/README.md. If one of these fails on your PR, rename your file
/// (take the next free number after pulling develop) – do not change the test.
/// </summary>
public class SqlScriptNamesTests
{
    public static TheoryData<string> Modules => new() { "Identity", "Booking.Core", "Lab", "OfficeHours" };

    private static Assembly ModuleAssembly(string name) => name switch
    {
        "Identity" => typeof(IdentityModule).Assembly,
        "Booking.Core" => typeof(BookingModule).Assembly,
        "Lab" => typeof(LabModule).Assembly,
        "OfficeHours" => typeof(OfficeHoursModule).Assembly,
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Fact]
    public void Booking_ships_its_table_script()
    {
        var assembly = typeof(BookingModule).Assembly;
        SqlScriptRunner.ScriptNames(assembly).ShouldContain("001_create_booking_tables.sql");
        SqlScriptRunner.ReadScript(assembly, "001_create_booking_tables.sql").ShouldContain("no_overlapping_active_reservations");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Every_module_ships_at_least_one_schema_file(string module) =>
        SqlScriptRunner.ScriptNames(ModuleAssembly(module)).ShouldNotBeEmpty();

    [Theory]
    [MemberData(nameof(Modules))]
    public void File_names_follow_NNN_lowercase_name(string module)
    {
        var assembly = ModuleAssembly(module);
        foreach (var folder in new[] { SqlScriptRunner.SchemaFolder, SqlScriptRunner.SeedFolder })
            foreach (var name in SqlScriptRunner.ScriptNames(assembly, folder))
                SqlScriptRunner.FileNamePattern().IsMatch(name)
                    .ShouldBeTrue($"{module}/{folder}/{name}: use 3 digits, an underscore and lowercase, e.g. 001_create_resources.sql");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void No_two_files_of_a_module_share_a_number(string module)
    {
        var assembly = ModuleAssembly(module);
        foreach (var folder in new[] { SqlScriptRunner.SchemaFolder, SqlScriptRunner.SeedFolder })
        {
            var duplicates = SqlScriptRunner.ScriptNames(assembly, folder)
                .GroupBy(n => n[..3])
                .Where(g => g.Count() > 1)
                .Select(g => string.Join(" + ", g))
                .ToList();
            duplicates.ShouldBeEmpty(
                $"{module}/{folder}: two files use the same number. The PR merged second takes the next free number.");
        }
    }

    [Fact]
    public void Checksum_ignores_Windows_line_endings()
    {
        SqlScriptRunner.Checksum("CREATE TABLE x (id int);\r\nSELECT 1;\r\n")
            .ShouldBe(SqlScriptRunner.Checksum("CREATE TABLE x (id int);\nSELECT 1;\n"));
    }

    [Fact]
    public void Checksum_changes_when_the_SQL_changes()
    {
        SqlScriptRunner.Checksum("CREATE TABLE x (id int);")
            .ShouldNotBe(SqlScriptRunner.Checksum("CREATE TABLE x (id bigint);"));
    }
}
