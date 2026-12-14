using Architecture = ArchUnitNET.Domain.Architecture;
using Assembly = System.Reflection.Assembly;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Bookademic.Booking.Core;
using Bookademic.Identity;
using Bookademic.Lab;
using Bookademic.OfficeHours;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Bookademic.ArchitectureTests;

public class ModuleBoundaryTests
{
    private static readonly Assembly Identity = typeof(IdentityModule).Assembly;
    private static readonly Assembly BookingCore = typeof(BookingModule).Assembly;
    private static readonly Assembly Lab = typeof(LabModule).Assembly;
    private static readonly Assembly OfficeHours = typeof(OfficeHoursModule).Assembly;
    private static readonly Assembly BookingContracts = typeof(Bookademic.Booking.Contracts.IBookingEngine).Assembly;
    private static readonly Assembly LabContracts = typeof(Bookademic.Lab.Contracts.TrainingGranted).Assembly;
    private static readonly Assembly OfficeHoursContracts = typeof(Bookademic.OfficeHours.Contracts.IAppointmentLookup).Assembly;

    private static readonly Assembly[] InternalModules = [Identity, BookingCore, Lab, OfficeHours];

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(Identity, BookingCore, Lab, OfficeHours, BookingContracts, LabContracts, OfficeHoursContracts)
        .Build();

    public static TheoryData<string> ModuleNames => new() { "Identity", "Booking.Core", "Lab", "OfficeHours" };

    private static Assembly ByName(string name) => InternalModules.Single(a => a.GetName().Name == "Bookademic." + name);

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void A_module_never_references_the_internal_project_of_another_module(string module)
    {
        var assembly = ByName(module);
        var others = InternalModules.Where(a => a != assembly).Select(a => a.GetName().Name).ToHashSet();

        var forbidden = assembly.GetReferencedAssemblies().Select(r => r.Name).Where(others.Contains).ToList();

        forbidden.ShouldBeEmpty($"{assembly.GetName().Name} may use other modules only through their *.Contracts project.");
    }

    [Fact]
    public void Contracts_projects_depend_on_nothing_of_ours()
    {
        foreach (var contracts in new[] { BookingContracts, LabContracts, OfficeHoursContracts })
            contracts.GetReferencedAssemblies()
                .Where(r => r.Name!.StartsWith("Bookademic.", StringComparison.Ordinal))
                .ShouldBeEmpty($"{contracts.GetName().Name} must stay a plain contract.");
    }

    [Fact]
    public void Lab_and_OfficeHours_use_M2_only_through_IBookingEngine_contracts() =>
        Types().That().ResideInAssembly(Lab).Or().ResideInAssembly(OfficeHours)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(BookingCore))
            .Check(Architecture);
}
