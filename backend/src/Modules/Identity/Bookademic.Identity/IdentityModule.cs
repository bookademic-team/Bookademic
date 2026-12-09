using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Identity;

/// <summary>M1 Identity – service registration. Endpoints are the controllers in Controllers/. Token VALIDATION is in the API host (ADR-0002); token ISSUING belongs here (US-02).</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.SchemaName);
        // US-04 Mehmet: services.AddScoped<IEventHandler<ReservationStatusChanged>, ...>(); etc.
        // Register your services here, e.g. services.AddScoped<ResourceService>();
        return services;
    }
}
