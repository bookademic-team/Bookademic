using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Jobs;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.Booking.Core;

/// <summary>M2 Booking Core – service registration. Endpoints are the controllers in Controllers/. Program.cs calls these two methods only.</summary>
public static class BookingModule
{
    public static IServiceCollection AddBookingModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<BookingDbContext>(BookingDbContext.SchemaName);
        services.AddScoped<BookingEngine>();
        services.AddScoped<IBookingEngine>(sp => sp.GetRequiredService<BookingEngine>());
        services.AddHostedService<PendingExpiryJob>();   // US-08 Mürsel: close PENDING requests after their start
        services.AddScoped<ReservationQueryService>();   // US-08 Mürsel
        services.AddScoped<CalendarService>();   // US-10 Emir
        services.AddScoped<IReservationStatistics, ReservationStatistics>();   // US-05 Sıla (usage report of M1)
        services.AddScoped<NoShowService>();   // US-15 Mirac (ADR-0008)
        services.AddHostedService<NoShowJob>();   // US-15 Mirac: runs NoShowService every 5 minutes
        // Register your services here, e.g. services.AddScoped<ResourceService>();
        return services;
    }
}
