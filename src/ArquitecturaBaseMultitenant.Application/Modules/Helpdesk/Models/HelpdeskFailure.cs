namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Clave indivisible del incidente. Solo una falla global explícita carece de organización.</summary>
public sealed record HelpdeskFailureKey(Guid? OrganizationId, string Fingerprint);

/// <summary>Diagnóstico exclusivo de Plataforma. No contiene estado del registro, parámetros, mensaje ni ruta.</summary>
public sealed record HelpdeskFailure(HelpdeskFailureKey Key, DateTime OccurredAtUtc, string Category,
    int EventId, string? ExceptionType, string? TraceId)
{
    public override string ToString() => nameof(HelpdeskFailure);
}

/// <summary>Consumo de altas del ámbito y día UTC, leído bajo bloqueo con el tope vigente del módulo.</summary>
internal sealed record HelpdeskFailureQuota(Guid? OrganizationId, DateOnly Day, int Created, int Limit);

/// <summary>Estado del pedido existente, incluida la resolución para la que ya se solicitó reapertura.</summary>
internal sealed record HelpdeskFailureIncident(HelpdeskFailureKey Key, long Occurrences, DateTime? ClosedAtUtc,
    Guid? Resolution, Guid? ReopenedResolution);

/// <summary>La decisión solo propone el siguiente cambio. El guardado debe volver a comprobar el ámbito.</summary>
internal enum HelpdeskFailureAction { Reject, QuotaExceeded, Create, Count, Reopen }

/// <summary>El contador y la resolución se aplican juntos en la misma transacción que la decisión.</summary>
internal sealed record HelpdeskFailureDecision(HelpdeskFailureAction Action, long Occurrences, Guid? ReopenResolution = null);
