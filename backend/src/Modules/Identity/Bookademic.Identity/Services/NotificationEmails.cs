using System.Threading.Channels;
using Bookademic.Identity.Domain;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bookademic.Identity.Services;

/// <summary>A user who gets an e-mail copy of a notification.</summary>
public sealed record EmailRecipient(Guid UserId, string Email, string FullName);

/// <summary>ADR-0003 §3: the bounded in-memory queue between the request and <see cref="EmailDispatcher"/>. Lost on restart by design.</summary>
public sealed class EmailQueue(IOptions<SmtpOptions> options)
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(Math.Max(1, options.Value.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait,   // with Wait, TryWrite returns false when full, so the caller can log it
            SingleReader = true
        });

    /// <summary>False when the queue is full; never waits.</summary>
    public bool TryEnqueue(EmailMessage message) => _channel.Writer.TryWrite(message);

    public ChannelReader<EmailMessage> Reader => _channel.Reader;
}

/// <summary>
/// US-23 (#48, FR-M1-10): turns every saved US-04 notification into an e-mail for the queue, so e-mail covers exactly
/// the same events. Never throws and never waits for SMTP: the request stays fast and the business operation and the
/// in-app notification are never undone by e-mail (NFR-REL-06, assumption A6).
/// </summary>
public sealed class NotificationEmailer(EmailQueue queue, IOptions<SmtpOptions> options, ILogger<NotificationEmailer> logger)
{
    /// <summary>Queues one e-mail per notification whose recipient is known. Returns how many were queued.</summary>
    public int Enqueue(IReadOnlyCollection<Notification> notifications, IReadOnlyDictionary<Guid, EmailRecipient> recipients)
    {
        var o = options.Value;
        if (!o.IsEnabled) return 0;   // no SMTP host configured (tests, local run without Mailpit)

        var queued = 0;
        foreach (var notification in notifications)
        {
            if (!recipients.TryGetValue(notification.UserId, out var recipient)) continue;
            if (queue.TryEnqueue(Build(notification, recipient, o.AppUrl))) queued++;
            else
                logger.LogWarning("E-mail queue is full; e-mail for notification {NotificationId} ({Type}) is dropped",
                    notification.Id, notification.Type);
        }
        return queued;
    }

    /// <summary>Plain-text e-mail: the subject names the event, the body repeats the in-app text.</summary>
    public static EmailMessage Build(Notification notification, EmailRecipient recipient, string appUrl)
    {
        var link = appUrl.TrimEnd('/') + "/notifications";
        var body =
            $"Hello {recipient.FullName},\n\n" +
            $"{notification.Message}\n\n" +
            $"See all your notifications in Bookademic: {link}\n\n" +
            "This is an automatic message from Bookademic. Please do not reply.";
        return new EmailMessage(recipient.Email, recipient.FullName, Subject(notification.Type), body);
    }

    public static string Subject(NotificationType type) => type switch
    {
        NotificationType.RESERVATION_APPROVED => "Bookademic: your reservation was approved",
        NotificationType.RESERVATION_REJECTED => "Bookademic: your reservation was rejected",
        NotificationType.RESERVATION_CANCELLED => "Bookademic: a reservation was cancelled",
        NotificationType.OFFICE_HOUR_CANCELLED => "Bookademic: an office hour was cancelled",
        NotificationType.APPOINTMENT_REDIRECTED => "Bookademic: your appointment was moved",
        NotificationType.TRAINING_GRANTED => "Bookademic: a training was recorded",
        _ => "Bookademic: new notification"
    };
}

/// <summary>
/// ADR-0003 §3: the BackgroundService of M1 that sends the queued e-mails. A failed send is tried again after each of
/// <see cref="SmtpOptions.EffectiveRetryDelays"/> (5 s, 30 s, 2 min), then logged as an error. Up to
/// <see cref="MaxParallel"/> messages are in flight, so one message that waits for a retry does not hold back the others.
/// Logs carry the subject only, never the address (no personal data in logs).
/// </summary>
public sealed class EmailDispatcher(EmailQueue queue, IEmailSender sender, IOptions<SmtpOptions> options,
    TimeProvider clock, ILogger<EmailDispatcher> logger) : BackgroundService
{
    public const int MaxParallel = 8;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var slots = new SemaphoreSlim(MaxParallel);
        var inFlight = new List<Task>();
        try
        {
            await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
            {
                await slots.WaitAsync(stoppingToken);
                inFlight.RemoveAll(t => t.IsCompleted);
                inFlight.Add(Task.Run(async () =>
                {
                    try { await DeliverAsync(message, stoppingToken); }
                    finally { slots.Release(); }
                }, CancellationToken.None));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down: unsent messages are lost by design, the in-app notifications stay
        }
        await Task.WhenAll(inFlight);
    }

    /// <summary>One message with its retries. True when it was sent. Never throws, except on shutdown.</summary>
    public async Task<bool> DeliverAsync(EmailMessage message, CancellationToken ct)
    {
        var delays = options.Value.EffectiveRetryDelays;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await sender.SendAsync(message, ct);
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception ex) when (attempt < delays.Count)
            {
                logger.LogWarning(ex, "Sending e-mail \"{Subject}\" failed (attempt {Attempt}); retrying in {Delay}",
                    message.Subject, attempt + 1, delays[attempt]);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sending e-mail \"{Subject}\" failed after {Attempts} attempts; it is dropped",
                    message.Subject, attempt + 1);
                return false;
            }

            try { await Task.Delay(delays[attempt], clock, ct); }
            catch (OperationCanceledException) { return false; }
        }
    }
}
