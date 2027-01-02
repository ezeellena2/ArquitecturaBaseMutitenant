using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Un trabajo de un módulo retirado se trata igual que un identificador desconocido.</summary>
public static class ScheduledJobErrors
{
    public const string NotFoundCode = "Platform.ScheduledJob.NotFound";
    public const string NotConfigurableCode = "Platform.ScheduledJob.NotConfigurable";
    public const string TurnedOffCode = "Platform.ScheduledJob.TurnedOff";

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "Scheduled job not found.");
    public static readonly Error NotConfigurable = Error.UnprocessableEntity(NotConfigurableCode, "This job cannot be changed or run on demand.");
    public static readonly Error TurnedOff = Error.Conflict(TurnedOffCode, "The job is paused or disabled.");
}
