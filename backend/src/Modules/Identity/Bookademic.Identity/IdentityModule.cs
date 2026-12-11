using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Identity;

/// <summary>M1 Identity – service registration. Endpoints are the controllers in Controllers/. Token VALIDATION is in the API host (ADR-0002); token ISSUING belongs here (US-02).</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.SchemaName);

        // US-01 register
        services.AddOptions<RegistrationOptions>().BindConfiguration(RegistrationOptions.SectionName);
        services.AddSingleton<EmailDomainPolicy>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();   // PBKDF2 (ADR-0002 §2)
        services.AddScoped<RegistrationService>();

        // US-02 login, JWT issuing, GET /users/me
        services.AddSingleton<JwtTokenIssuer>();
        services.AddScoped<LoginService>();

        // US-04 Mehmet: services.AddScoped<IEventHandler<ReservationStatusChanged>, ...>(); etc.
        return services;
    }
}
