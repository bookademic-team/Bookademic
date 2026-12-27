using System.Net;
using System.Net.Sockets;
using System.Text;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>
/// US-23 (#48, FR-M1-10, ADR-0003 §3): an e-mail copy of every US-04 notification goes into the queue after the rows
/// are saved; the dispatcher sends it with 3 retries and logs the failure. E-mail never changes the saved rows.
/// </summary>
public class NotificationEmailTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _clock = new(Now);

    private static IOptions<SmtpOptions> Smtp(Action<SmtpOptions>? change = null)
    {
        var o = new SmtpOptions
        {
            Host = "mailpit",
            Port = 1025,
            AppUrl = "http://localhost:5173/",
            RetryDelays = [TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero]
        };
        change?.Invoke(o);
        return Options.Create(o);
    }

    private static (NotificationEmailer Emailer, EmailQueue Queue) Emailer(IOptions<SmtpOptions>? options = null)
    {
        options ??= Smtp();
        var queue = new EmailQueue(options);
        return (new NotificationEmailer(queue, options, NullLogger<NotificationEmailer>.Instance), queue);
    }

    private static List<EmailMessage> Drain(EmailQueue queue)
    {
        var list = new List<EmailMessage>();
        while (queue.Reader.TryRead(out var m)) list.Add(m);
        return list;
    }

    private static async Task<User> AddUserAsync(IdentityDbContext db, string name)
    {
        var user = User.RegisterStudent($"{Guid.NewGuid():N}@ankarabilim.edu.tr", name, Now);
        user.SetPasswordHash("hash");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static NotificationDraft Draft(Guid userId, NotificationType type = NotificationType.RESERVATION_APPROVED,
        string message = "Your lab reservation for 22 Dec 2026, 10:00–12:00 was approved.") =>
        new(userId, type, message, Guid.NewGuid());

    private NotificationService Service(IdentityDbContext db, NotificationEmailer emailer) =>
        new(db, _clock, NullLogger<NotificationService>.Instance, emailer);

    // ---- NotificationService → queue ----------------------------------------------------------------

    [Fact]
    public async Task Each_saved_notification_is_queued_once_for_its_user()
    {
        await using var db = IdentityTestDb.Create();
        var ayse = await AddUserAsync(db, "Ayşe Yılmaz");
        var ali = await AddUserAsync(db, "Ali Demir");
        var (emailer, queue) = Emailer();

        var written = await Service(db, emailer).CreateAsync(
            [Draft(ayse.Id), Draft(ali.Id, NotificationType.OFFICE_HOUR_CANCELLED, "Office hour cancelled.")],
            CancellationToken.None);

        written.ShouldBe(2);
        var mails = Drain(queue);
        mails.Count.ShouldBe(2);
        var toAyse = mails.Single(m => m.To == ayse.Email);
        toAyse.ToName.ShouldBe("Ayşe Yılmaz");
        toAyse.Subject.ShouldBe("Bookademic: your reservation was approved");
        toAyse.Body.ShouldContain("Hello Ayşe Yılmaz,");
        toAyse.Body.ShouldContain("Your lab reservation for 22 Dec 2026, 10:00–12:00 was approved.");
        toAyse.Body.ShouldContain("http://localhost:5173/notifications");
        mails.Single(m => m.To == ali.Email).Subject.ShouldBe("Bookademic: an office hour was cancelled");
    }

    [Fact]
    public async Task An_unknown_user_gets_neither_a_row_nor_an_email()
    {
        await using var db = IdentityTestDb.Create();
        var (emailer, queue) = Emailer();

        (await Service(db, emailer).CreateAsync([Draft(Guid.NewGuid())], CancellationToken.None)).ShouldBe(0);

        Drain(queue).ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_an_smtp_host_nothing_is_queued_and_the_notification_is_saved()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db, "Ayşe Yılmaz");
        var (emailer, queue) = Emailer(Smtp(o => o.Host = ""));

        (await Service(db, emailer).CreateAsync([Draft(me.Id)], CancellationToken.None)).ShouldBe(1);

        Drain(queue).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_full_queue_drops_the_email_but_not_the_notification()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db, "Ayşe Yılmaz");
        var (emailer, queue) = Emailer(Smtp(o => o.QueueCapacity = 1));

        var written = await Service(db, emailer).CreateAsync([Draft(me.Id), Draft(me.Id)], CancellationToken.None);

        written.ShouldBe(2);
        db.Notifications.Count().ShouldBe(2);
        Drain(queue).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Without_an_emailer_the_service_works_as_in_US_04()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db, "Ayşe Yılmaz");

        (await new NotificationService(db, _clock, NullLogger<NotificationService>.Instance)
            .CreateAsync([Draft(me.Id)], CancellationToken.None)).ShouldBe(1);
    }

    [Theory]
    [InlineData(NotificationType.RESERVATION_APPROVED, "approved")]
    [InlineData(NotificationType.RESERVATION_REJECTED, "rejected")]
    [InlineData(NotificationType.RESERVATION_CANCELLED, "cancelled")]
    [InlineData(NotificationType.OFFICE_HOUR_CANCELLED, "office hour")]
    [InlineData(NotificationType.APPOINTMENT_REDIRECTED, "moved")]
    [InlineData(NotificationType.TRAINING_GRANTED, "training")]
    public void Every_notification_type_has_its_own_subject(NotificationType type, string word)
    {
        var subject = NotificationEmailer.Subject(type);
        subject.ShouldStartWith("Bookademic: ");
        subject.ShouldContain(word);
    }

    // ---- EmailDispatcher: retries -------------------------------------------------------------------

    private EmailDispatcher Dispatcher(IEmailSender sender, ILogger<EmailDispatcher>? logger = null) =>
        new(new EmailQueue(Smtp()), sender, Smtp(), _clock, logger ?? NullLogger<EmailDispatcher>.Instance);

    private static readonly EmailMessage Mail = new("ayse@ankarabilim.edu.tr", "Ayşe Yılmaz", "Bookademic: test", "Hello");

    [Fact]
    public async Task A_send_that_fails_twice_is_retried_and_then_delivered()
    {
        var sender = new FlakySender(failures: 2);

        (await Dispatcher(sender).DeliverAsync(Mail, CancellationToken.None)).ShouldBeTrue();

        sender.Attempts.ShouldBe(3);
    }

    [Fact]
    public async Task A_send_that_always_fails_is_tried_4_times_then_logged_as_an_error()
    {
        var sender = new FlakySender(failures: int.MaxValue);
        var log = new ListLogger<EmailDispatcher>();

        (await Dispatcher(sender, log).DeliverAsync(Mail, CancellationToken.None)).ShouldBeFalse();

        sender.Attempts.ShouldBe(4);   // first try + 3 retries (NFR-REL-06)
        log.Entries.Count(e => e.Level == LogLevel.Warning).ShouldBe(3);
        log.Entries.Count(e => e.Level == LogLevel.Error).ShouldBe(1);
        log.Entries.ShouldAllBe(e => !e.Message.Contains("ayse@ankarabilim.edu.tr"));   // no address in the log
    }

    [Fact]
    public void The_default_retry_delays_are_5_s_30_s_and_2_min()
    {
        new SmtpOptions().EffectiveRetryDelays.ShouldBe(
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)]);
    }

    [Fact]
    public async Task The_background_service_sends_what_is_queued()
    {
        var options = Smtp();
        var queue = new EmailQueue(options);
        var sender = new FlakySender(failures: 0);
        var dispatcher = new EmailDispatcher(queue, sender, options, TimeProvider.System, NullLogger<EmailDispatcher>.Instance);
        await dispatcher.StartAsync(CancellationToken.None);

        queue.TryEnqueue(Mail).ShouldBeTrue();
        await sender.FirstSend.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await dispatcher.StopAsync(CancellationToken.None);

        sender.Attempts.ShouldBe(1);
    }

    // ---- SmtpEmailSender (MailKit) against a tiny SMTP server ---------------------------------------

    [Fact]
    public async Task Smtp_sender_delivers_the_message_over_smtp()
    {
        await using var server = FakeSmtpServer.Start();
        var sender = new SmtpEmailSender(Smtp(o => { o.Host = "127.0.0.1"; o.Port = server.Port; }));

        await sender.SendAsync(Mail, CancellationToken.None);

        var session = await server.ReceivedAsync();
        session.ShouldContain("MAIL FROM:<no-reply@ankarabilim.edu.tr>");
        session.ShouldContain("RCPT TO:<ayse@ankarabilim.edu.tr>");
        session.ShouldContain("Hello");
    }

    [Fact]
    public async Task Smtp_sender_throws_when_the_server_is_unreachable()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();   // nobody listens on this port now, like a stopped Mailpit
        var sender = new SmtpEmailSender(Smtp(o => { o.Host = "127.0.0.1"; o.Port = port; o.TimeoutMilliseconds = 2000; }));

        await Should.ThrowAsync<Exception>(() => sender.SendAsync(Mail, CancellationToken.None));
    }

    // ---- helpers ------------------------------------------------------------------------------------

    private sealed class FlakySender(int failures) : IEmailSender
    {
        public int Attempts { get; private set; }
        public TaskCompletionSource FirstSend { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            Attempts++;
            if (Attempts <= failures) throw new IOException("mailpit is down");
            FirstSend.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    /// <summary>A minimal SMTP server for one session: answers every command and records what the client sent.</summary>
    private sealed class FakeSmtpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly Task<string> _session;

        private FakeSmtpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _session = Task.Run(RunAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public static FakeSmtpServer Start() => new();

        public Task<string> ReceivedAsync() => _session.WaitAsync(TimeSpan.FromSeconds(10));

        private async Task<string> RunAsync()
        {
            using var client = await _listener.AcceptTcpClientAsync();
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
            var log = new StringBuilder();

            await writer.WriteLineAsync("220 localhost fake ESMTP");
            while (await reader.ReadLineAsync() is { } line)
            {
                log.AppendLine(line);
                var command = line.ToUpperInvariant();
                if (command.StartsWith("EHLO") || command.StartsWith("HELO"))
                    await writer.WriteLineAsync("250 localhost");
                else if (command.StartsWith("DATA"))
                {
                    await writer.WriteLineAsync("354 end with <CRLF>.<CRLF>");
                    while (await reader.ReadLineAsync() is { } body && body != ".") log.AppendLine(body);
                    await writer.WriteLineAsync("250 queued");
                }
                else if (command.StartsWith("QUIT"))
                {
                    await writer.WriteLineAsync("221 bye");
                    break;
                }
                else
                    await writer.WriteLineAsync("250 ok");
            }
            return log.ToString();
        }

        public ValueTask DisposeAsync()
        {
            _listener.Stop();
            return ValueTask.CompletedTask;
        }
    }
}
