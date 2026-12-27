using Bookademic.Booking.Contracts;
using Bookademic.Lab.Contracts;
using Bookademic.Lab.Eligibility;
using Bookademic.Lab.Persistence;
using Bookademic.Lab.Services;
using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Lab;

/// <summary>M3 Lab – service registration. Endpoints are the controllers in Controllers/.</summary>
public static class LabModule
{
    public static IServiceCollection AddLabModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<LabDbContext>(LabDbContext.SchemaName);
        services.AddScoped<IEligibilityPolicy, LabEligibilityPolicy>();   // US-06 Mürsel
        services.AddScoped<ResourceService>();   // US-11 Melih
        services.AddScoped<ResourceSearchService>();   // US-12 Sıla
        services.AddScoped<LabApprovalService>();   // US-13 Melih
        services.AddScoped<TrainingService>();   // US-14 Melih
        services.AddScoped<MaintenanceService>();   // US-16 Melih
        services.AddScoped<HandoverService>();   // US-15 Mirac
        services.AddScoped<IReservationDescriber, LabReservationDescriber>();   // US-10 Emir (calendar titles)
        services.AddScoped<IResourceDirectory, ResourceDirectory>();   // US-05 Sıla (usage report of M1)
        return services;
    }
}
