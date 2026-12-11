using Bookademic.OfficeHours.Persistence;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.OfficeHours;

/// <summary>M4 Office Hours – service registration. Endpoints are the controllers in Controllers/.</summary>
public static class OfficeHoursModule
{
    public static IServiceCollection AddOfficeHoursModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<OfficeHoursDbContext>(OfficeHoursDbContext.SchemaName);
        // US-18 Emir: services.AddScoped<IEligibilityPolicy, DailyAppointmentLimitPolicy>();
        // US-18 Emir: services.AddScoped<IAppointmentLookup, AppointmentLookup>();
        services.AddScoped<OfficeHourService>();   // US-17 Emir
        // Register your services here, e.g. services.AddScoped<ResourceService>();
        return services;
    }
}
