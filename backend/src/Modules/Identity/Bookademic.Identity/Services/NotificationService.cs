using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Bookademic.Identity.Services;

/// <summary>A notification to be written: recipient, type, text and the related reservation (optional).</summary>
public sealed record NotificationDraft(Guid UserId, NotificationType Type, string Message, Guid? ReservationId);

/// <summary>
/// US-04: writes notifications for the event handlers and lists the caller's notifications (FR-M1-07, FR-M1-08).
/// US-23 (Sıla): after the rows are saved, the <see cref="NotificationEmailer"/> queues an e-mail copy of each (FR-M1-10).
/// It is optional so the unit tests of US-04 keep working without it.
/// </summary>
public class NotificationService(IdentityDbContext db, TimeProvider clock, ILogger<NotificationService> logger,
    NotificationEmailer? emailer = null)
{
    /// <summary>GET /notifications: only the caller's rows, newest first.</summary>
    public async Task<IReadOnlyList<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly) query = query.Where(n => !n.Read);

        var rows = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .ToListAsync(ct);
        return rows.Select(NotificationDto.From).ToList();
    }

    /// <summary>
    /// Writes the notifications in one SaveChanges. Runs after the business transaction has committed (ADR-0003),
    /// so a failure here is logged and never undoes the business operation (FR-M1-07). Returns the number written.
    /// </summary>
    public async Task<int> CreateAsync(IReadOnlyCollection<NotificationDraft> drafts, CancellationToken ct)
    {
        if (drafts.Count == 0) return 0;
        try
        {
            // Only existing accounts can receive a notification (FK → users.id). An unknown id is skipped, not an error.
            var ids = drafts.Select(d => d.UserId).Distinct().ToList();
            var recipients = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
                .Select(u => new EmailRecipient(u.Id, u.Email, u.FullName))
                .ToDictionaryAsync(u => u.UserId, ct);
            var known = recipients.Keys.ToList();
            var skipped = ids.Except(known).ToList();
            if (skipped.Count > 0)
                logger.LogWarning("No notification for unknown user ids {UserIds}", skipped);

            var now = clock.GetUtcNow();
            var rows = drafts
                .Where(d => known.Contains(d.UserId))
                .Select(d => new Notification(d.UserId, d.Type, d.Message, d.ReservationId, now))
                .ToList();
            if (rows.Count == 0) return 0;

            db.Notifications.AddRange(rows);
            await db.SaveChangesAsync(ct);

            // US-23: only after the rows are saved. Queued, not sent here: the request never waits for SMTP (ADR-0003 §3).
            emailer?.Enqueue(rows, recipients);
            return rows.Count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not write {Count} notification(s) of type {Type}",
                drafts.Count, drafts.First().Type);
            db.ChangeTracker.Clear(); // do not let a failed row be saved later by another SaveChanges in this request
            return 0;
        }
    }

    /// <summary>The user's full name, for texts about another person (TRAINING_GRANTED). Null if unknown.</summary>
    public Task<string?> FindNameAsync(Guid userId, CancellationToken ct) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (string?)u.FullName).FirstOrDefaultAsync(ct);
}
