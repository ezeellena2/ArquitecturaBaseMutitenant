namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Identidad del pedido de la organización para cotejar antes de entregar el resumen.</summary>
internal sealed record HelpdeskFailureRequestRow(Guid RequestId, HelpdeskFailureSummaryRow Summary);

/// <summary>Detalle técnico de Plataforma sin mensaje, estado del registro ni traza de la solicitud.</summary>
internal sealed record HelpdeskFailureRow(Guid Id, Guid? OrganizationId, DateTime OccurredAtUtc, long Occurrences,
    HelpdeskFailureDiagnosis Diagnosis)
{
    public override string ToString() => nameof(HelpdeskFailureRow);
}

/// <summary>Estado releído bajo bloqueo. Pending incluye reapertura, entrega incierta, detenida o sincronización pendiente.</summary>
internal sealed record HelpdeskFailureRetentionRow(HelpdeskFailureKey Key, DateTime LastChangedAtUtc,
    DateTime? ClosedAtUtc, bool Linked, bool Pending);
