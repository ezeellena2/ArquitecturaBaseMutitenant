using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Un trabajo de un módulo retirado se trata igual que un identificador desconocido.</summary>
public static class ScheduledJobErrors
{
    public const string NotFoundCode = "Platform.ScheduledJob.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "Scheduled job not found.");
}
