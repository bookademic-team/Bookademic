namespace Bookademic.SharedKernel.Errors;

/// <summary>
/// Throw this from any module when a business rule rejects a request.
/// The API turns it into an RFC 9457 problem response with the given status and <c>code</c>.
/// Example: <c>throw DomainException.Conflict(ErrorCodes.SlotUnavailable, "The slot is already booked.");</c>
/// </summary>
public class DomainException(int status, string code, string? detail = null)
    : Exception(detail ?? code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Detail { get; } = detail;

    public static DomainException BadRequest(string code, string? detail = null) => new(400, code, detail);
    public static DomainException Forbidden(string? detail = null, string code = ErrorCodes.Forbidden) => new(403, code, detail);
    public static DomainException NotFound(string? detail = null) => new(404, ErrorCodes.NotFound, detail);
    public static DomainException Conflict(string code, string? detail = null) => new(409, code, detail);
}
