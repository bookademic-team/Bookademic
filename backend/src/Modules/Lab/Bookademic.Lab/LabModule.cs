using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Lab;

/// <summary>M3 Lab – service registration. Endpoints are the controllers in Controllers/.</summary>
public static class LabModule
{
    public static IServiceCollection AddLabModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<LabDbContext>(LabDbContext.SchemaName);
        // US-06 Mürsel: services.AddScoped<IEligibilityPolicy, LabEligibilityPolicy>();
        // Register your services here, e.g. services.AddScoped<ResourceService>();
        return services;
    }
}
