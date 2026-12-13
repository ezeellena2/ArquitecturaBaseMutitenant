using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

public static class RequestErrors
{
    public const string InvalidRequestCode = "Request.Invalid";
    public static readonly Error InvalidRequest = Error.Validation(InvalidRequestCode, "The submission is invalid.");

    public const string ConcurrencyConflictCode = "General.ConcurrencyConflict";
    public static readonly Error ConcurrencyConflict = Error.Conflict(ConcurrencyConflictCode, "The record changed.");

    public const string InProgressCode = "Request.InProgress";
    public static readonly Error InProgress = Error.Conflict(InProgressCode, "The request is still being processed.");
    public const string IdempotencyKeyReusedCode = "Request.IdempotencyKeyReused";
    public static readonly Error IdempotencyKeyReused = Error.Validation(IdempotencyKeyReusedCode, "The key belongs to another request.");
}
