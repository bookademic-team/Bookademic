using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;
using Bookademic.Lab.Contracts;
using Bookademic.SharedKernel.Events;

namespace Bookademic.Identity.Events;

/// <summary>
/// US-04 for US-14: TRAINING_GRANTED to every instructor who gave the student an active lab approval for the
/// category (FR-M3-08). M3 sends their ids in the event, so M1 never reads lab tables. No ids → nobody.
/// </summary>
public sealed class TrainingGrantedHandler(NotificationService notifications) : IEventHandler<TrainingGranted>
{
    public async Task HandleAsync(TrainingGranted e, CancellationToken ct)
    {
        if (e.ApprovingInstructorIds.Count == 0) return;

        var message = NotificationMessages.TrainingGranted(await notifications.FindNameAsync(e.StudentId, ct), e.DeviceCategory);
        var drafts = e.ApprovingInstructorIds
            .Distinct()
            .Select(id => new NotificationDraft(id, NotificationType.TRAINING_GRANTED, message, null))
            .ToList();
        await notifications.CreateAsync(drafts, ct);
    }
}
