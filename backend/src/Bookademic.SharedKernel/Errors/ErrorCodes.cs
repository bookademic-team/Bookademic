namespace Bookademic.SharedKernel.Errors;

/// <summary>
/// The <c>ErrorCode</c> enum of the OpenAPI contract (docs/api/openapi.yaml, v0.2.6).
/// Every problem response carries one of these values in its <c>code</c> field.
/// Add a value here only together with the same change in openapi.yaml.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string InvalidInterval = "INVALID_INTERVAL";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string EmailDomainNotAllowed = "EMAIL_DOMAIN_NOT_ALLOWED";
    public const string EmailAlreadyRegistered = "EMAIL_ALREADY_REGISTERED";
    public const string SlotUnavailable = "SLOT_UNAVAILABLE";
    public const string LabApprovalRequired = "LAB_APPROVAL_REQUIRED";
    public const string TrainingRequired = "TRAINING_REQUIRED";
    public const string ResourceInMaintenance = "RESOURCE_IN_MAINTENANCE";
    public const string InvalidStateTransition = "INVALID_STATE_TRANSITION";
    public const string CancellationWindowPassed = "CANCELLATION_WINDOW_PASSED";
    public const string DuplicateSerialNumber = "DUPLICATE_SERIAL_NUMBER";
    public const string ScheduleOverlap = "SCHEDULE_OVERLAP";
    public const string DailyAppointmentLimit = "DAILY_APPOINTMENT_LIMIT";
    public const string NotATrainingAppointment = "NOT_A_TRAINING_APPOINTMENT";
    public const string TrainingAlreadyGranted = "TRAINING_ALREADY_GRANTED";
    public const string InvalidHandoverCode = "INVALID_HANDOVER_CODE";
    public const string NoAvailableSlot = "NO_AVAILABLE_SLOT";
    public const string TooManyRequests = "TOO_MANY_REQUESTS";

    /// <summary>Default code for a status code when the thrower did not give one.</summary>
    public static string? ForStatus(int? status) => status switch
    {
        400 => ValidationError,
        401 => Unauthorized,
        403 => Forbidden,
        404 => NotFound,
        429 => TooManyRequests,
        _ => null
    };
}
