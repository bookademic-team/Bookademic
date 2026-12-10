using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// The API with a fake M4 appointment lookup, for US-13 and US-14 (and a recorder for TrainingGranted). The appointment status lives in M2 (the appointment id
/// is the reservation id), so a test writes a real booking.reservations row and registers the M4 view of it here.
/// This keeps the M3 tests independent of the M4 tables (US-17/US-18) while M2 is still the real one.
/// </summary>
public static class LabAppointmentFixture
{
    private static readonly FakeAppointmentLookup Lookup = new();
    private static readonly Lock Gate = new();
    private static WebApplicationFactory<Program>? _app;

    /// <summary>One shared host per test run, on top of the PostgreSQL container of <see cref="ApiFactory"/>.</summary>
    public static WebApplicationFactory<Program> App(ApiFactory api)
    {
        lock (Gate)
        {
            return _app ??= api.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAppointmentLookup>();
                services.AddSingleton<IAppointmentLookup>(Lookup);
                // US-14: see the TrainingGranted events that M1 will use for notifications (US-04).
                services.AddSingleton<TrainingGrantedRecorder>();
                services.AddScoped<IEventHandler<TrainingGranted>>(sp => sp.GetRequiredService<TrainingGrantedRecorder>());
            }));
        }
    }

    public static HttpClient ClientAs(ApiFactory api, string role, Guid? userId = null)
    {
        var client = App(api).CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(userId ?? Guid.NewGuid(), role));
        return client;
    }

    public static HttpClient Anonymous(ApiFactory api) => App(api).CreateClient();

    /// <summary>
    /// An appointment as M4 (lookup) and M2 (reservation with the given status) see it.
    /// Each call uses its own slot id and time, so tests never overlap each other. By default the appointment is in the
    /// future; <paramref name="startsAt"/> sets the start (US-14: a training is recorded only after it has started).
    /// </summary>
    public static async Task<AppointmentInfo> CreateAppointmentAsync(ApiFactory api, Guid hostId, Guid studentId,
        ScheduleType type, ReservationStatus status, string? deviceCategory = null, DateTimeOffset? startsAt = null)
    {
        var start = startsAt ?? DateTimeOffset.UtcNow.AddDays(1).AddMinutes(Random.Shared.Next(0, 500_000));
        var info = new AppointmentInfo(Guid.NewGuid(), Guid.NewGuid(), hostId, studentId, type,
            type == ScheduleType.TRAINING ? deviceCategory ?? "Oscilloscope" : deviceCategory,
            start, start.AddMinutes(20));

        await using var scope = App(api).Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(new Reservation(info.Id, ReservationKind.APPOINTMENT, Guid.NewGuid(), studentId,
            info.StartsAt, info.EndsAt, purpose: null, status));
        await db.SaveChangesAsync();

        Lookup.Add(info);
        return info;
    }

    /// <summary>An appointment that M4 knows but M2 does not (should not happen; the API answers 404).</summary>
    public static AppointmentInfo RegisterLookupOnly(Guid hostId, Guid studentId, ScheduleType type)
    {
        var startsAt = DateTimeOffset.UtcNow.AddDays(2);
        var info = new AppointmentInfo(Guid.NewGuid(), Guid.NewGuid(), hostId, studentId, type, null, startsAt, startsAt.AddMinutes(20));
        Lookup.Add(info);
        return info;
    }

    private sealed class FakeAppointmentLookup : IAppointmentLookup
    {
        private readonly ConcurrentDictionary<Guid, AppointmentInfo> _items = new();

        public void Add(AppointmentInfo info) => _items[info.Id] = info;

        public Task<AppointmentInfo?> FindAsync(Guid appointmentId, CancellationToken ct = default) =>
            Task.FromResult(_items.TryGetValue(appointmentId, out var info) ? info : null);
    }
}
