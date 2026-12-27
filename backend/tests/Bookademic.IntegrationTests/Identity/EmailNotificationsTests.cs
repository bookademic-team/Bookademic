using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>
/// US-23 (#48, FR-M1-10) against the real API and PostgreSQL: the same events as US-04 also send an e-mail,
/// and an SMTP failure neither undoes the operation nor the in-app notification (NFR-REL-06, assumption A6).
/// </summary>
[Collection(ApiCollection.Name)]
public class EmailNotificationsTests(ApiFactory api)
{
    private static readonly DateTimeOffset Tomorrow10 = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);
    private static readonly RecordingSender Outbox = new();
    private static WebApplicationFactory<Program>? _recording;
    private static WebApplicationFactory<Program>? _unreachable;

    /// <summary>The API with e-mail switched on and a recording sender in place of SMTP.</summary>
    private WebApplicationFactory<Program> Recording => _recording ??= api.WithWebHostBuilder(b =>
    {
        b.UseSetting("Smtp:Host", "recording.invalid");
        b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(Outbox));
    });

    /// <summary>The real MailKit sender, pointed at a port nobody listens on, like a stopped Mailpit container.</summary>
    private WebApplicationFactory<Program> Unreachable => _unreachable ??= api.WithWebHostBuilder(b =>
    {
        b.UseSetting("Smtp:Host", "127.0.0.1");
        b.UseSetting("Smtp:Port", FreePort().ToString());
        b.UseSetting("Smtp:TimeoutMilliseconds", "2000");
        for (var i = 0; i < 3; i++) b.UseSetting($"Smtp:RetryDelays:{i}", "00:00:00.100");
    });

    /// <summary>E-mail is sent in the background (ADR-0003 §3), so the test waits for it.</summary>
    private static async Task<EmailMessage[]> WaitForMailAsync(string address, int expected = 1)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        EmailMessage[] mails;
        while ((mails = Outbox.To(address)).Length < expected && DateTime.UtcNow < until) await Task.Delay(50);
        return mails;
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static HttpClient AssistantOf(WebApplicationFactory<Program> app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(Guid.NewGuid(), Roles.ResearchAssistant));
        return client;
    }

    private async Task<User> AddUserAsync(string name = "Ayşe Yılmaz")
    {
        var user = User.RegisterStudent($"mail-{Guid.NewGuid():N}@ankarabilim.edu.tr", name, DateTimeOffset.UtcNow);
        user.SetPasswordHash("not-used-in-these-tests");
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<Guid> InsertPendingAsync(Guid ownerId, ReservationStatus status = ReservationStatus.PENDING)
    {
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, Guid.NewGuid(), ownerId, Tomorrow10,
            Tomorrow10.AddHours(1), "integration test", status);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, status, ownerId, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<int> CountNotificationsAsync(Guid userId)
    {
        await using var scope = api.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Notifications.CountAsync(n => n.UserId == userId);
    }

    [Fact]
    public async Task Approving_a_lab_request_sends_one_email_to_the_owner()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner.Id);

        (await AssistantOf(Recording).PostAsync($"/api/v1/reservations/{id}/approve", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var mail = (await WaitForMailAsync(owner.Email)).ShouldHaveSingleItem();
        mail.Subject.ShouldBe("Bookademic: your reservation was approved");
        mail.Body.ShouldContain("Hello Ayşe Yılmaz,");
        mail.Body.ShouldContain("Your lab reservation for ");
        (await CountNotificationsAsync(owner.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task Rejecting_sends_the_reason_by_email()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner.Id);

        (await AssistantOf(Recording).PostAsync($"/api/v1/reservations/{id}/reject",
            System.Net.Http.Json.JsonContent.Create(new { reason = "Device is booked for a course" })))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var mail = (await WaitForMailAsync(owner.Email)).ShouldHaveSingleItem();
        mail.Subject.ShouldBe("Bookademic: your reservation was rejected");
        mail.Body.ShouldContain("Reason: Device is booked for a course");
    }

    [Fact]
    public async Task A_failed_transition_sends_no_email()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner.Id, ReservationStatus.APPROVED);

        (await AssistantOf(Recording).PostAsync($"/api/v1/reservations/{id}/approve", null))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await Task.Delay(500);   // give the background sender time to send anything it wrongly got
        Outbox.To(owner.Email).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unreachable_smtp_server_does_not_undo_the_approval_or_the_in_app_notification()
    {
        var owner = await AddUserAsync();
        var id = await InsertPendingAsync(owner.Id);

        // NFR-REL-06: 200 at once – the request does not wait for SMTP, the retries run in the background.
        var client = AssistantOf(Unreachable);   // starts the host before the clock runs
        var started = DateTime.UtcNow;
        (await client.PostAsync($"/api/v1/reservations/{id}/approve", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (DateTime.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(5));

        await using var scope = api.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IBookingEngine>().GetAsync(id))!.Status
            .ShouldBe(ReservationStatus.APPROVED);
        (await CountNotificationsAsync(owner.Id)).ShouldBe(1);
    }

    /// <summary>Shared by the tests of this class; each test looks only at its own new user's address.</summary>
    private sealed class RecordingSender : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _sent = new();

        public EmailMessage[] To(string address) =>
            _sent.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase)).ToArray();

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            _sent.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
