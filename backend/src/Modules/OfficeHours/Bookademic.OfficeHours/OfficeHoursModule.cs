using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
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
        services.AddScoped<OfficeHourService>();   // US-17 Emir
        services.AddScoped<DailyAppointmentLimitPolicy>();   // US-18 Emir
        services.AddScoped<IEligibilityPolicy>(sp => sp.GetRequiredService<DailyAppointmentLimitPolicy>());
        services.AddScoped<IAppointmentLookup, AppointmentLookup>();
        services.AddScoped<AppointmentService>();
        services.AddScoped<IReservationDescriber, AppointmentDescriber>();   // US-10 Emir
         services.AddScoped<DayCancellationService>();   // US-20 Mirac
        services.AddScoped<RedirectService>();   // US-21 Emir
        services.AddScoped<IOfficeHourUsage, OfficeHourUsage>();   // US-05 Sıla (usage report of M1)
        // Register your services here, e.g. services.AddScoped<ResourceService>();
        return services;
    }
}
