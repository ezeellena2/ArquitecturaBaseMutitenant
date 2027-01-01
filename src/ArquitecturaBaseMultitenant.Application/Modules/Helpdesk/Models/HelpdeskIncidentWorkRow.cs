namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Solo la referencia y la revisión entre el retiro del resumen y la limpieza de la central.</summary>
public sealed record HelpdeskIncidentWorkRow(Guid Id, HelpdeskFailureKey Key, long Occurrences, DateTime LastChangedAtUtc,
    bool Withdraw)
{
    public Domain.Helpdesk.HelpdeskRequestStatus? Status { get; init; }
    public bool Reconciled { get; init; }
}
