using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Bookademic.Identity.Services;

/// <summary>
/// US-23 (#48): settings of the SMTP service, section "Smtp" (env: Smtp__Host, Smtp__Port …).
/// Docker Compose points it at Mailpit (host "mailpit", port 1025). Without a host no e-mail is sent,
/// so the tests and a local run without Mailpit work unchanged.
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    /// <summary>ADR-0003 §3: a failed send is tried again after 5 s, 30 s and 2 min, then logged.</summary>
    public static readonly TimeSpan[] DefaultRetryDelays =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>SMTP server. Empty = e-mail is switched off.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 25;

    /// <summary>STARTTLS. Mailpit needs no TLS; a real SMTP service usually does.</summary>
    public bool EnableSsl { get; set; }

    /// <summary>Optional login for a real SMTP service. Never put it in appsettings.json; use environment variables.</summary>
    public string? Username { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = "no-reply@ankarabilim.edu.tr";

    public string FromName { get; set; } = "Bookademic";

    /// <summary>Address of the web app, for the link in the e-mail.</summary>
    public string AppUrl { get; set; } = "http://localhost:5173";

    /// <summary>Time limit of one send attempt.</summary>
    public int TimeoutMilliseconds { get; set; } = 10000;

    /// <summary>Waits before the retries. Null = <see cref="DefaultRetryDelays"/>; the tests set short ones.</summary>
    public TimeSpan[]? RetryDelays { get; set; }

    /// <summary>Messages waiting to be sent. When the queue is full a new e-mail is dropped and logged (the in-app notification stays).</summary>
    public int QueueCapacity { get; set; } = 500;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Host);

    public IReadOnlyList<TimeSpan> EffectiveRetryDelays => RetryDelays ?? DefaultRetryDelays;
}

/// <summary>One plain-text e-mail to one recipient.</summary>
public sealed record EmailMessage(string To, string ToName, string Subject, string Body);

/// <summary>Sends one e-mail. Throws when the send fails; <see cref="EmailDispatcher"/> retries and logs.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Sends with MailKit (ADR-0003 §3) to the configured SMTP service.</summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = options.Value;
        var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mail.To.Add(new MailboxAddress(message.ToName, message.To));
        mail.Subject = message.Subject;
        mail.Body = new TextPart("plain") { Text = message.Body };

        using var client = new SmtpClient { Timeout = o.TimeoutMilliseconds };
        await client.ConnectAsync(o.Host!, o.Port, o.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(o.Username))
            await client.AuthenticateAsync(o.Username, o.Password ?? "", ct);
        await client.SendAsync(mail, ct);
        await client.DisconnectAsync(true, ct);
    }
}
