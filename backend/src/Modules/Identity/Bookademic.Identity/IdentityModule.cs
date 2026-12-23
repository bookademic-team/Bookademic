using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Events;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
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

        // US-03 admin assigns roles, every change in identity.audit_log
        services.AddScoped<RoleAssignmentService>();

        // US-05 usage report, GET /reports/usage (FR-M1-09); reads M2, M3 and M4 through their contracts
        services.AddScoped<UsageReportService>();

        // US-04 in-app notifications: one handler per event of ADR-0003, GET /notifications
        services.AddScoped<NotificationService>();
        services.AddScoped<IEventHandler<ReservationStatusChanged>, ReservationStatusChangedHandler>();
        services.AddScoped<IEventHandler<OfficeHourDayCancelled>, OfficeHourDayCancelledHandler>();
        services.AddScoped<IEventHandler<AppointmentRedirected>, AppointmentRedirectedHandler>();
        services.AddScoped<IEventHandler<TrainingGranted>, TrainingGrantedHandler>();

        // US-23 Sıla: e-mail copy of every notification through SMTP (Mailpit in development), FR-M1-10
        services.AddOptions<SmtpOptions>().BindConfiguration(SmtpOptions.SectionName);
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<NotificationEmailer>();
        services.AddHostedService<EmailDispatcher>();   // ADR-0003 §3: sends the queue in the background, 3 retries
        return services;
    }
}
