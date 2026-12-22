namespace Vitalink.Application.Common;

/// <summary>
/// Thrown by services for EXPECTED failures (validation, access, conflicts). The API
/// middleware turns it into RFC 7807 ProblemDetails with a stable errorCode the frontend
/// maps to an Arabic message. Unexpected exceptions become a generic 500 without details.
/// </summary>
public class ServiceException : Exception
{
    public int Status { get; }
    public string ErrorCode { get; }
    public IDictionary<string, string[]>? Errors { get; }

    public ServiceException(int status, string errorCode, string message, IDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Status = status;
        ErrorCode = errorCode;
        Errors = errors;
    }

    public static ServiceException NotFound(string what = "Resource") => new(404, "NOT_FOUND", $"{what} not found");
    public static ServiceException AccessDenied() => new(403, "ACCESS_DENIED", "You do not have access to this resource");
    public static ServiceException Validation(IDictionary<string, string[]> errors) => new(400, "VALIDATION_FAILED", "Validation failed", errors);
}
